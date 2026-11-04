import hashlib
import numpy as np
from mel_reference import filterbank

csharp = np.array([np.array([np.float32(v) for v in line.split()]) for line in open("/spike/fb.txt")], dtype=np.float32)
ref = filterbank()

def negzero(a):
    return int(np.sum(np.signbit(a.ravel())))

print("neg zeros csharp", negzero(csharp), "reference", negzero(ref))
print("raw text has -0 entries:", sum(1 for line in open("/spike/fb.txt") for v in line.split() if v == "-0"))
print("checksums", hashlib.sha256(csharp.tobytes()).hexdigest()[:16], hashlib.sha256(ref.tobytes()).hexdigest()[:16])
print("checksums after canonicalising -0", hashlib.sha256((csharp + 0.0).tobytes()).hexdigest()[:16], hashlib.sha256((ref + 0.0).tobytes()).hexdigest()[:16])
