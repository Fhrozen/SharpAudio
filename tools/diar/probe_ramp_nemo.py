import sys, inspect
import numpy as np, torch
sys.path.insert(0, "/spike/tools/diar")
from mel_reference import checksum, mel_frames
from nemo.collections.asr.models import SortformerEncLabelModel
model = SortformerEncLabelModel.restore_from("/cache/diar-checkpoint/sortformer_v2.nemo", map_location="cpu")
model.eval(); pp = model.preprocessor
lines = ["training %s dither %s pre_emphasis %s" % (pp.training, pp.dither, pp.pre_emphasis)]
lines += inspect.getsource(pp.get_features).splitlines()[:60]
open("/spike/tools/diar/out_ramp.txt", "w").write("\n".join(lines))
