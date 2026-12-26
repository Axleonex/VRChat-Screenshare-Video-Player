"""Check decoded samples, aspect fit, relay budget and monotonic packet cadence."""
from array import array
import json
from pathlib import Path
import subprocess
import sys

directory, path, silent, still = sys.argv[1:]


def ffmpeg(*args):
    return subprocess.check_output([Path(directory) / "ffmpeg.exe", "-v", "error", "-i", path, *args, "-"])


probe = json.loads(subprocess.check_output([Path(directory) / "ffprobe.exe", "-v", "error", "-of", "json",
    "-show_entries", "packet=stream_index,dts_time:format=duration,bit_rate", path]))
assert int(probe["format"]["bit_rate"]) < 2_000_000
ends = []
for index in (0, 1):
    times = [float(p["dts_time"]) for p in probe["packets"] if p["stream_index"] == index]
    assert times and all(0 < b-a < 0.22 for a, b in zip(times, times[1:]))
    ends.append(times[-1])
assert abs(ends[0] - ends[1]) < 0.12
samples = array("h", ffmpeg("-vn", "-ac", "1", "-ar", "8000", "-f", "s16le"))
peak = max(map(abs, samples))
assert peak <= 2 if int(silent) else peak > 1000
raw = ffmpeg("-an", "-vf", "fps=7,scale=32:18", "-pix_fmt", "rgb24", "-f", "rawvideo")
size = 32 * 18 * 3
frames = [raw[i:i+size] for i in range(0, len(raw), size)]
assert len(frames) >= 18
center = (9 * 32 + 16) * 3
if int(still):
    assert all(frame[center+2] > 175 for frame in frames), "still frame was lost"
else:
    blue = [frame[center+2] for frame in frames]
    assert max(blue) - min(blue) > 90 and frames[3][center+1] > 55, "missing motion"
    assert max(frames[-2][0:3]) < 15 and frames[-2][center+1] > 55, "missing letterbox after resize"
print(f"PASS decoded video, audio peak {peak}, timestamp skew {abs(ends[0]-ends[1]):.3f}s")
