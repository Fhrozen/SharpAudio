import hashlib
import numpy as np

rows = [np.array([np.float32(v) for v in line.split()], dtype=np.float32) for line in open("/spike/test-results/fb.txt")]
fb = np.array(rows)
print("rows", len(fb), "cols", fb[0].size)
print("checksum", hashlib.sha256(fb.ravel().tobytes()).hexdigest()[:16])
