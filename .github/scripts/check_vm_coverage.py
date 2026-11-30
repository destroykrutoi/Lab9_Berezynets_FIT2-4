"""Перевірка покриття рядків класів ViewModel за звітом coverlet (Cobertura). Код виходу 1, якщо нижче порогу."""
import glob
import sys
import xml.etree.ElementTree as ET

results_dir, threshold = sys.argv[1], float(sys.argv[2])
covered = total = 0
per_class = {}
for path in glob.glob(f"{results_dir}/**/coverage.cobertura.xml", recursive=True):
    for cls in ET.parse(path).getroot().iter("class"):
        name = cls.get("name", "")
        if ".ViewModels." not in name:
            continue
        base = name.split("/")[0].split("<")[0]
        for line in cls.iter("line"):
            total += 1
            hit = int(line.get("hits", "0")) > 0
            covered += hit
            c, t = per_class.get(base, (0, 0))
            per_class[base] = (c + hit, t + 1)

for name, (c, t) in sorted(per_class.items()):
    print(f"{name:60s} {100 * c / t:6.1f} %")
rate = 100 * covered / total if total else 0
print(f"ViewModels total: {rate:.1f} % ({covered}/{total} lines), threshold {threshold:.0f} %")
sys.exit(0 if rate >= threshold else 1)
