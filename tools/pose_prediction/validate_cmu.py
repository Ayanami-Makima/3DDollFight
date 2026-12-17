"""Recompute the two exported checkpoints' validation scores using only NumPy."""

import hashlib
import json

import numpy as np

if __package__:
    from . import manifold_v2 as v2
    from .training_data import cmu_samples
else:
    import manifold_v2 as v2
    from training_data import cmu_samples


def validate():
    reference = json.loads((v2.v1.ROOT / "evaluation/training.json").read_text(encoding="utf-8"))
    samples, clips = cmu_samples()
    counts = {name: len(split["history"]) for name, split in samples.items()}
    if clips != reference["clips"] or counts != reference["windows"]:
        raise ValueError(f"CMU split differs from the training record: {counts}")

    val = samples["validation"]
    features = v2.batch_features(val["history"], val["stamps"])
    weights = 1.0 + val["mask"]
    weights[:, v2.v1.ROOT_JOINT] = 0
    scores = {}
    for key, filename in (("p1", "pose-mlp-p1.bin"), ("v2", "pose-mlp.bin")):
        path = v2.MODELS / filename
        record = reference[key]
        if hashlib.sha256(path.read_bytes()).hexdigest() != record["sha256"]:
            raise ValueError(f"Checkpoint does not match the training record: {filename}")
        pred = v2.predict(*features, v2.load_weights(path))
        error = np.linalg.norm(pred - val["target"], axis=-1) * 1000
        per_step = (error * weights[:, None]).sum((0, 2)) / weights.sum()
        mean = v2.v1.validation_mpjpe(error, weights[:, None])
        np.testing.assert_allclose(per_step, record["per_step_mm"], rtol=0, atol=0.002)
        np.testing.assert_allclose(mean, record["validation_mm"], rtol=0, atol=0.002)
        scores[key] = {"mean_mm": round(mean, 4), "per_step_mm": per_step.round(4).tolist()}
    return {"windows": counts, "scores": scores}


if __name__ == "__main__":
    print(json.dumps(validate(), indent=2))
