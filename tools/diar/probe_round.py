import hashlib
import numpy as np
from mel_reference import filterbank

def checksum(v, decimals=4):
    r = np.round(np.asarray(v, dtype=np.float32).ravel(), decimals).astype(np.float32)
    return hashlib.sha256(r.tobytes()).hexdigest()[:16]

csharp = np.array([np.array([np.float32(v) for v in line.split()]) for line in open("/spike/fb.txt")], dtype=np.float32)
ref = filterbank()
print("ref rounded4", checksum(ref))
print("csharp rounded4", checksum(csharp))
print("agree", checksum(ref) == checksum(csharp))
