import UnityPy
from pathlib import Path

BUNDLE = Path(r"D:\SteamLibrary\steamapps\common\Esports Manager 2026\EsportsManager_Data\StreamingAssets\aa\StandaloneWindows64\d12843323e40f7355a442f9b6142b853.bundle")
OUT = Path(r".\assets\vanilla_sponsors_png")
OUT.mkdir(parents=True, exist_ok=True)

env = UnityPy.load(str(BUNDLE))
# Map container paths -> objects
sponsor_objs = []
for path, obj in env.container.items():
    low = path.lower()
    if "sponsor" in low and obj.type.name in ("Texture2D", "Sprite"):
        sponsor_objs.append((path, obj))

print(f"Found {len(sponsor_objs)} sponsor assets in container")
saved = 0
seen_names = set()
for path, obj in sponsor_objs:
    try:
        data = obj.read()
        name = getattr(data, "m_Name", None) or getattr(data, "name", None) or Path(path).stem
        if name in seen_names:
            continue
        seen_names.add(name)
        img = data.image
        # Save as PNG (resize to max 256px for crisp lightweight HTML embedding)
        img = img.convert("RGBA")
        out_p = OUT / f"{name}.png"
        img.save(out_p, "PNG", optimize=True)
        saved += 1
    except Exception as e:
        print("  err:", path, e)

print(f"Extracted {saved} vanilla sponsor PNGs -> {OUT}")
# Show first 15 filenames
for p in sorted(OUT.glob("*.png"))[:15]:
    print("  sample:", p.name)
