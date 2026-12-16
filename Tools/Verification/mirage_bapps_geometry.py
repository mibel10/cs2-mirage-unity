"""Offline checks of the authored B Apps seam; not a PhysX or original CS2 test."""
import argparse
import math
import re
from pathlib import Path

parser = argparse.ArgumentParser()
parser.add_argument("scene", nargs="?", default="Assets/Scenes/CS2Prototype.unity")
args = parser.parse_args()
scene = Path(args.scene).read_text(encoding="utf8")

def transform(identifier):
    match = re.search(rf"(?ms)^--- !u!4 &{identifier}\n(.*?)(?=^--- |\Z)", scene)
    assert match, f"Transform {identifier} ausente"
    def values(key):
        entry = re.search(rf"^  m_Local{key}: \{{([^}}]+)\}}$", match[1], re.M)
        assert entry, key
        return {k: float(v) for item in entry[1].split(", ") for k, v in [item.split(": ")]}
    return values("Position"), values("Scale"), values("Rotation")

floor, fs, _ = transform(2023625580)
ramp, rs, rq = transform(1690600717)
wall, ws, _ = transform(905312889)
low_z = max(floor["z"] - fs["z"]/2, ramp["z"] - rs["z"]/2, wall["z"] + ws["z"]/2)
high_z = min(floor["z"] + fs["z"]/2, ramp["z"] + rs["z"]/2)
theta = 2 * math.atan2(rq["z"], rq["w"])
seam_x = floor["x"] + fs["x"]/2
seam_y = ramp["y"] + (seam_x-ramp["x"])*math.tan(theta) + rs["y"]/2/math.cos(theta)
floor_y = floor["y"] + fs["y"]/2
bottom_y = ramp["y"] + rs["x"]/2*math.sin(theta) + rs["y"]/2*math.cos(theta)
high_x = ramp["x"] - rs["x"]/2*math.cos(theta) - rs["y"]/2*math.sin(theta)
print(f"B Apps: abertura {max(0, high_z-low_z):.3f}m; desnível {abs(seam_y-floor_y):.3f}m; base {bottom_y:.3f}m")
assert high_z-low_z >= 4.4 and low_z+.35 < ramp["z"] < high_z-.35, "Junção bloqueada"
assert theta < 0 and abs(seam_y-floor_y) <= .08, "Rampa não acompanha o piso"
assert abs(bottom_y) <= .10 and seam_x-high_x >= .20, "Entradas sem apoio contínuo"
