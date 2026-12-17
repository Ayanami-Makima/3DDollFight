"""Check the inputs for a fresh Unity import and the two tracking models."""

import argparse
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
UNITY = ROOT / "unity"
ASSETS = UNITY / "Assets"
RESOURCES = ASSETS / "Resources"
GAME = RESOURCES / "DollFight"
STREAMING = ASSETS / "StreamingAssets/DollFight"
MODELS = ROOT / "tools/hand_tracking/models"
STAGES = ("QuayMachinery", "BelfryVault", "SummitSanctum", "QuakeDohyo", "StoneOrrery")
SCENES = (
    "Scenes/DollFight",
    "Scenes/SaintMauriceDuel",
    "Scenes/CloudDuel",
    "AstraUnity/DualCameraGame",
    "AstraUnity/SingleCameraGame",
)
POINTER = b"version https://git-lfs.github.com/spec/v1"


def required_files():
    for name in SCENES:
        yield ASSETS / f"{name}.unity"
    for name in ("duel", "player-1-motion", "player-2-motion"):
        yield STREAMING / f"{name}.json"
    roster = json.loads((GAME / "Characters.json").read_text(encoding="utf-8"))
    if len({c["id"] for c in roster["characters"]}) != 4:
        raise ValueError("Expected four distinct fighters")
    for character in roster["characters"]:
        if character["modelKind"] == "prefab":
            yield RESOURCES / (character["resourcePath"] + ".prefab")
        else:
            yield STREAMING / character["modelFile"]
    for name in STAGES:
        yield GAME / f"StageCraft/Sets/{name}.glb"
    props = list((GAME / "StageCraft/Props").glob("*.glb"))
    if len(props) < 10:
        raise ValueError("Incomplete StageCraft prop collection")
    yield from props
    manifest = json.loads((UNITY / "Packages/manifest.json").read_text(encoding="utf-8"))
    for uri in manifest["dependencies"].values():
        if uri.startswith("file:"):
            yield (UNITY / "Packages" / uri.removeprefix("file:")).resolve()
    yield MODELS / "hand_landmarker.task"
    yield MODELS / "pose_landmarker_lite.task"
    yield GAME / "PosePrediction/pose-mlp.bytes"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--allow-lfs-pointers", action="store_true", help="Only check paths in a CI checkout."
    )
    args = parser.parse_args()
    files = set(required_files())
    for path in ASSETS.rglob("*"):
        if path.name.endswith(".meta") or not path.is_file() or path.name.startswith("."):
            continue
        files.add(path)
        files.add(path.with_name(path.name + ".meta"))
    problems = []
    for path in sorted(files):
        if not path.is_file() or not path.stat().st_size:
            problems.append(f"Missing or empty: {path.relative_to(ROOT)}")
            continue
        with path.open("rb") as source:
            head = source.read(len(POINTER))
        if head == POINTER:
            if not args.allow_lfs_pointers:
                problems.append(f"Run git lfs pull: {path.relative_to(ROOT)}")
        elif path.suffix == ".glb" and not head.startswith(b"glTF"):
            problems.append(f"Invalid GLB: {path.relative_to(ROOT)}")
    if problems:
        raise SystemExit("\n".join(problems))
    print(f"Checked {len(files)} files for Unity, five stages, four fighters and tracking.")


if __name__ == "__main__":
    main()
