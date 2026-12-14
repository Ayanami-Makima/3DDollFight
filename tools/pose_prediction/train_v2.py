"""Train the short and multi-scale predictors, without writing to Unity Resources.

Requires PyTorch 2.x in the training environment only. NumPy is sufficient for
inference and the replay benchmark. No Astra recording is read here.
"""

import argparse
import hashlib
import json
import math
import os
from pathlib import Path

# Some Windows training environments bundle separate OpenMP runtimes with
# NumPy MKL and PyTorch. Keep validation BLAS single-threaded in this process.
os.environ.setdefault("MKL_THREADING_LAYER", "SEQUENTIAL")

import numpy as np
import torch

if __package__:
    from . import evaluate as v1
    from . import manifold_v2 as v2
    from .training_data import cmu_samples
else:
    import evaluate as v1
    import manifold_v2 as v2
    from training_data import cmu_samples


def prepare(samples, features, device):
    mot, ctx, meta = features
    y = v1._to_body(samples["target"], meta["ux"][:, None, None], meta["uz"][:, None, None])
    visible = meta["vis_last"]
    seen = meta["ever_seen"]
    length = meta["bone_len"]
    project = (length > 0.015) & seen & seen[:, v1.PARENT_SAFE]
    subject = samples["subject"]
    _, ids, counts = np.unique(subject, return_inverse=True, return_counts=True)
    subject_weight = np.sqrt(counts.mean() / counts[ids])
    w = (1 + 1.5 * samples["mask"]) * (
        1 + 0.6 * (samples["speed"] >= 1.35) + 0.6 * samples["reversal"]
    )
    w *= subject_weight[:, None] * (1 + 0.25 * samples["static"][:, None])
    w[:, v1.ROOT_JOINT] = 0
    val_w = 1.0 + samples["mask"]
    val_w[:, v1.ROOT_JOINT] = 0
    data = {
        "mot": mot,
        "ctx": ctx,
        "anchor": meta["anchor"] - meta["anchor"][:, v1.PARENT_SAFE],
        "gate": meta["obs_gate"],
        "length": length,
        "project": project,
        "visible": visible,
        "target": y,
        "target_bone": y - y[:, :, v1.PARENT_SAFE],
        "weight": w,
        "val_weight": val_w,
    }
    return {
        k: torch.as_tensor(v, device=device, dtype=torch.bool if v.dtype == bool else torch.float32)
        for k, v in data.items()
    }


def initial_weights(short, prior, device):
    # The P1 run has only eight-frame features and 32 channels. Pad at export so
    # it can share the exact same production loader and evaluation code as V2.
    m, c, h = (18, 22, 32) if short else (v2.MOTION, v2.CONTEXT, v2.HIDDEN)
    w = [
        torch.randn(m, h, device=device) * 0.12,
        torch.randn(c, h, device=device) * 0.06,
        torch.zeros(h, device=device),
        torch.zeros(h, 4, device=device),
        torch.zeros(c, 4, device=device),
    ]
    w[4][0] = 16 if short else 2.5
    if prior is not None:
        for p, old in zip(w[:3], prior[:3], strict=True):
            p[..., :32] = torch.as_tensor(old[..., :32], device=device)
        w[3][:32] = torch.as_tensor(prior[3][:32], device=device)
    for p in w[: 4 if short else 5]:
        p.requires_grad_()
    return w


def forward(d, w, ancestors, drop_long=False):
    wm, wc, bc, wo, wg = w
    m = d["mot"][..., : wm.shape[0]]
    c = d["ctx"][..., : wc.shape[0]]
    if drop_long:
        # Expose the network to a real eight-frame startup. All long inputs and
        # the flag disappear together, while short features stay identical.
        keep = (torch.rand((len(m), 1, 1, 1), device=m.device) >= 0.30).float()
        m = torch.cat((m[..., :18], m[..., 18:] * keep), dim=-1)
        c = torch.cat((c[..., :22], c[..., 22:] * keep), dim=-1)
    hm = torch.tanh(m @ wm)
    context = 2 * torch.sigmoid(c @ wc + bc)
    raw = ((hm * context) @ wo).permute(0, 3, 1, 2)
    confidence = torch.sigmoid(c @ wg).permute(0, 3, 1, 2)
    cap = float(v1.RESIDUAL_CAP)
    res = cap * torch.tanh(raw / cap) * d["gate"][:, None, :, None] * confidence
    bone = d["anchor"][:, None] + res
    mag = torch.linalg.vector_norm(bone, dim=-1)
    length = d["length"][:, None]
    target_length = torch.where(
        d["visible"][:, None], mag.clamp(0.95 * length, 1.05 * length), length
    )
    scale = torch.where(
        d["project"][:, None] & (mag > 1e-6), target_length / mag.clamp_min(1e-6), 1
    )
    projected = bone * scale[..., None]
    return ancestors @ projected, projected


def loss_fn(pred, bone, d):
    err = pred - d["target"]

    def robust(delta, width):
        squared = delta.square().sum(-1)
        return torch.sqrt(squared + width**2) - width

    # Equal 1/30 s output spacing makes first and second differences proportional
    # to velocity and acceleration. Use displacement units for all four terms.
    p = robust(err, 0.012).mean(1)
    b = robust(bone - d["target_bone"], 0.010).mean(1)
    v = robust(torch.diff(err, dim=1), 0.006).mean(1)
    a = robust(torch.diff(err, n=2, dim=1), 0.004).mean(1)
    w = d["weight"]
    return ((p + 0.30 * b + 0.23 * v + 0.08 * a) * w).sum() / w.sum()


def export(weights):
    arrays = []
    for shape, p in zip(v2.SHAPES, weights, strict=True):
        arr = np.zeros(shape, dtype="<f4")
        arr[tuple(slice(n) for n in p.shape)] = p.detach().cpu().numpy()
        if not np.isfinite(arr).all():
            raise ValueError("Nonfinite model weights")
        arrays.append(arr)
    return arrays


def fit(data, epochs, short, prior, device, seed):
    torch.manual_seed(seed)
    tr, va = data["train"], data["validation"]
    ancestors = torch.as_tensor(v1.ANCESTOR_MAT, device=device)
    weights = initial_weights(short, prior, device)
    lr = 0.003 if short else 0.0015
    opt = torch.optim.AdamW([w for w in weights if w.requires_grad], lr=lr, weight_decay=0.001)
    best, best_epoch, best_state = math.inf, 0, None
    for epoch in range(1, epochs + 1):
        for group in opt.param_groups:
            group["lr"] = lr * (
                0.15 + 0.85 * (0.5 + 0.5 * math.cos(math.pi * (epoch - 1) / epochs))
            )
        for ix in torch.randperm(len(tr["mot"]), device=device).split(256):
            d = {k: torch.index_select(x, 0, ix) for k, x in tr.items()}
            pred, bone = forward(d, weights, ancestors, drop_long=not short)
            loss = loss_fn(pred, bone, d)
            opt.zero_grad(set_to_none=True)
            loss.backward()
            torch.nn.utils.clip_grad_norm_([w for w in weights if w.requires_grad], 1.0)
            opt.step()
        with torch.no_grad():
            pred, _ = forward(va, weights, ancestors)
            err = torch.linalg.vector_norm(pred - va["target"], dim=-1)
            w = va["val_weight"][:, None].expand_as(err)
            score = float((err * w).sum() / w.sum()) * 1000
            if not math.isfinite(score):
                raise FloatingPointError("Non-finite validation score")
            if score < best:
                best, best_epoch, best_state = score, epoch, export(weights)
            if epoch == 1 or epoch % 10 == 0 or epoch == epochs:
                print(
                    f"epoch {epoch}/{epochs} validation {score:.3f} mm, best {best:.3f}", flush=True
                )
    return best_state, best_epoch, best


def train(samples, clips, features, output, device, epochs=(50, 60), seed=2026):
    output.mkdir(parents=True, exist_ok=True)
    data = {k: prepare(s, features[k], device) for k, s in samples.items()}
    torch.set_num_threads(4)
    report = dict(
        clips=clips,
        windows={k: len(s["history"]) for k, s in samples.items()},
        seed=seed,
        torch=str(torch.__version__),
        numpy=np.__version__,
        steps=list(v2.STEPS),
        validation="MPJPE in mm, root excluded, masked joints x2, mean over four steps",
    )
    prior = None
    for name, short, n in (("p1", True, epochs[0]), ("v2", False, epochs[1])):
        print(f"Training {name} on {device}", flush=True)
        weights, epoch, best = fit(data, n, short, prior, device, seed)
        filename = "pose-mlp-p1.bin" if short else "pose-mlp.bin"
        raw = b"".join(a.tobytes() for a in weights)
        (output / filename).write_bytes(raw)
        prior = weights
        # Compare exported NumPy predictions with the training graph on the full split.
        val = samples["validation"]
        pred = v2.predict(*features["validation"], v2.load_weights(output / filename))
        err = np.linalg.norm(pred - val["target"], axis=-1) * 1000
        w = 1.0 + val["mask"]
        w[:, v1.ROOT_JOINT] = 0
        per_step = (err * w[:, None]).sum((0, 2)) / w.sum()
        np.testing.assert_allclose(per_step.mean(), best, rtol=0, atol=0.002)
        report[name] = dict(
            epochs=n,
            selected_epoch=epoch,
            sha256=hashlib.sha256(raw).hexdigest(),
            parameters=(18 + 22 + 1 + 4) * 32 if short else len(raw) // 4,
            validation_mm=round(float(per_step.mean()), 4),
            per_step_mm=per_step.round(4).tolist(),
        )
        (output / "training.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf8")
        print(report[name], flush=True)
    return report


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=v1.ROOT / ".scratch/manifold-v2")
    parser.add_argument("--epochs", nargs=2, type=int, default=(50, 60), metavar=("P1", "V2"))
    parser.add_argument("--device", default="cuda" if torch.cuda.is_available() else "cpu")
    args = parser.parse_args()
    if min(args.epochs) < 1:
        parser.error("Both epoch counts must be positive")
    samples, clips = cmu_samples()
    packed = {}
    for k, d in samples.items():
        print(f"Featurizing {k} ({len(d['history'])} windows)", flush=True)
        packed[k] = v2.batch_features(d["history"], d["stamps"])
    train(samples, clips, packed, args.output, args.device, args.epochs)


if __name__ == "__main__":
    main()
