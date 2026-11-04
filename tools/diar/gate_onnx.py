# Gate for step 13: load the exported Sortformer v2 graph in ORT, record the IO
# contract, and check ORT output against the torch golden preds for the fixture.
import hashlib
import sys

import numpy as np
import onnxruntime as ort
import soundfile as sf

sys.path.insert(0, "/spike/tools/diar")
from mel_reference import LOG_GUARD, filterbank, mel_frames

ONNX = "/cache/diar-checkpoint/sortformer_v2.onnx"
GOLDEN = "/cache/diar-checkpoint/sortformer_v2_golden_preds.npy"
WAV = "/spike/out_refs/NeMo-Speech.cpp/test_files/diar/ami_en2002d_2132.wav"


def peak_normalize(x):
    return x * (1.0 / (x.max() + 1e-3))


def main():
    opts = ort.SessionOptions()
    opts.intra_op_num_threads = 1
    session = ort.InferenceSession(ONNX, sess_options=opts)
    print("inputs:")
    for i in session.get_inputs():
        print(" ", i.name, i.shape, i.type)
    print("outputs:")
    for o in session.get_outputs():
        print(" ", o.name, o.shape, o.type)

    x, sr = sf.read(WAV, dtype="float32")
    assert sr == 16000
    print("samples", len(x), "frames", len(x) // 160)

    fe = mel_frames(peak_normalize(x), center_window=False)
    raw = np.asarray(fe, dtype=np.float32).ravel().tobytes()
    print("fe", fe.shape, "checksum", hashlib.sha256(raw).hexdigest()[:16])

    probs = session.run(None, {"features": fe.T[np.newaxis],
                               "features_length": np.array([fe.shape[1]], dtype=np.int64)})[0]
    print("probs", probs.shape)
    print("mean per spk", np.round(probs[0].mean(axis=0), 6))

    golden = np.load(GOLDEN)
    print("golden", golden.shape, np.round(golden[0].mean(axis=0), 6))
    print("max abs diff", float(np.abs(probs - golden).max()))

    big = np.zeros((1, 128, 5001), dtype=np.float32)
    try:
        session.run(None, {"features": big, "features_length": np.array([5001], dtype=np.int64)})
        print("5001 frames: ran")
    except Exception as e:
        print("5001 frames error:", str(e)[:200])


if __name__ == "__main__":
    main()
