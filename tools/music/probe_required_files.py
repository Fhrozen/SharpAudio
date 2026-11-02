"""Which bundle files does ORT actually need at runtime?

    docker compose -f docker-compose.test.yml --profile spike run --rm spike \
        /spike/tools/music/probe_required_files.py

The catalog's asset list is what gets downloaded, so it must contain exactly what a session needs. This
copies one graph into a scratch directory with and without its `*_chunks.json` manifest and loads it, so
the answer is observed rather than assumed. External `.data` files are referenced by name from the graph's
initializers, so they are expected to be required.
"""

import pathlib
import shutil
import tempfile

import onnx
import onnxruntime as ort

BUNDLE = pathlib.Path(__file__).resolve().parents[2] / "out_refs" / "stable-audio-3-small-music-onnx"

import json

for graph in ("text_encoder_q4", "dit_q4", "decoder_q4", "number_conditioner"):
    manifest = json.loads((BUNDLE / "onnx" / f"{graph}_chunks.json").read_text())
    files = [manifest["model"]] + [c["name"] for c in manifest.get("chunks", [])]
    print(f"{graph}: manifest names {files}")

    scratch = pathlib.Path(tempfile.mkdtemp())
    # Only the .onnx and the external .data files, no chunks.json.
    for name in files:
        if name.endswith(".json"):
            continue
        shutil.copy(BUNDLE / "onnx" / name, scratch / name)

    opts = ort.SessionOptions()
    opts.intra_op_num_threads = 1
    try:
        ort.InferenceSession(str(scratch / f"{graph}.onnx"), sess_options=opts,
                             providers=["CPUExecutionProvider"])
        print(f"  loads without chunks.json: OK")
    except Exception as ex:
        print(f"  loads without chunks.json: FAILED - {str(ex)[:150]}")
    shutil.rmtree(scratch, ignore_errors=True)
