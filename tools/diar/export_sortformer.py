# Export Sortformer v2 offline path (mel features -> (frames/8, 4) probs @ 80 ms) to ONNX.
import argparse
import numpy as np
import onnxruntime as ort
import soundfile as sf
import torch
from nemo.collections.asr.models import SortformerEncLabelModel

NEMO = "/cache/diar-checkpoint/sortformer_v2.nemo"
WAV = "/spike/out_refs/NeMo-Speech.cpp/test_files/diar/ami_en2002d_2132.wav"
OUT = "/cache/diar-checkpoint/sortformer_v2.onnx"


class OfflineGraph(torch.nn.Module):
    def __init__(self, model):
        super().__init__()
        self.model = model

    def forward(self, features, features_length):
        embs, lengths = self.model.frontend_encoder(
            processed_signal=features, processed_signal_length=features_length
        )
        return self.model.forward_infer(embs, lengths)


def peak_normalize(x):
    return x * (1.0 / (x.max() + 1e-3))


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--nemo", default=NEMO)
    p.add_argument("--wav", default=WAV)
    p.add_argument("--out", default=OUT)
    args = p.parse_args()
    nemo, wav, out = args.nemo, args.wav, args.out
    model = SortformerEncLabelModel.restore_from(nemo, map_location="cpu")
    model.streaming_mode = False
    model.eval()

    audio, sr = sf.read(wav)
    x = torch.from_numpy(audio.astype(np.float32)).unsqueeze(0)
    length = torch.tensor([x.shape[1]], dtype=torch.long)
    features, features_length = model.preprocessor(
        input_signal=peak_normalize(x), length=length
    )
    features = features[:, :, : int(features_length.max())]

    wrapper = OfflineGraph(model)
    with torch.no_grad():
        torch_probs = wrapper(features, features_length)

    torch.onnx.export(
        wrapper,
        (features, features_length),
        out,
        input_names=["features", "features_length"],
        output_names=["probs"],
        opset_version=17,
        dynamic_axes={"features": {2: "frames"}, "features_length": {0: "batch"}},
        dynamo=False,
    )

    model.eval()
    sess = ort.InferenceSession(out)
    print("inputs:", [(i.name, i.shape) for i in sess.get_inputs()])
    print("outputs:", [(o.name, o.shape) for o in sess.get_outputs()])

    onnx_probs = sess.run(None, {"features": features.numpy(), "features_length": features_length.numpy()})[0]
    print("probs", onnx_probs.shape, "max abs diff vs torch:", float(np.abs(onnx_probs - torch_probs.numpy()).max()))

    n = int(len(audio) * 0.4)
    x2 = torch.from_numpy(audio[:n].astype(np.float32)).unsqueeze(0)
    length2 = torch.tensor([n], dtype=torch.long)
    features2, features_length2 = model.preprocessor(input_signal=peak_normalize(x2), length=length2)
    features2 = features2[:, :, : int(features_length2.max())]
    with torch.no_grad():
        torch2 = wrapper(features2, features_length2)
    onnx2 = sess.run(None, {"features": features2.numpy(), "features_length": features_length2.numpy()})[0]
    print("dynamic frames", onnx2.shape, "max abs diff:", float(np.abs(onnx2 - torch2.numpy()).max()))

    print("golden fixture:", sr, round(len(audio) / sr, 3), "s", "frames", onnx_probs.shape[1])
    print("golden mean per speaker:", np.round(onnx_probs.mean(axis=1), 4).tolist())
    np.save(out.replace(".onnx", "_golden_preds.npy"), onnx_probs)


if __name__ == "__main__":
    main()
