from pathlib import Path
import re, sys
check_names = {
    'grounds': [r'Pig Pig[123] played Critters_sfx\.Pig_snort', r'Pig Pig[123] Squeal: .* audio=True',
                r'Pig Pig3 React: .* audio=True', r'Hedwig Hedwig0 follows HedwigSpline', r'Hedwig Hedwig0 reached InterpolationPoint1'],
    'grand': [r'Pig Pig0 played Critters_sfx\.Pig_snort', r'Pig Pig0 Squeal: .* audio=True', r'Pig Pig0 React: .* audio=True'],
    'spongify': [r'Hedwig Hedwig0 follows Hedwig:', r'Hedwig Hedwig0 reached InterpolationPoint1'],
    'card': [r'Hedwig Hedwig1 loop: owl_wing_flap', r'Hedwig Hedwig1 follows Carpath:', r'Hedwig Hedwig1 reached InterpolationPoint11'],
    'credits': [r'Hedwig Hedwig1 loop: owl_wing_flap', r'Hedwig Hedwig1 follows Carpath:', r'Hedwig Hedwig1 reached InterpolationPoint10'],
}
key, path = sys.argv[1:]
log = Path(path).read_text(encoding='utf-8', errors='replace')
print(key, [row for row in log.splitlines() if row.startswith('Campaign build ')])
bad = []
for check in check_names[key]:
    match = re.search(check, log)
    print('PASS' if match else 'FAIL', match[0] if match else check)
    if not match: bad.append(check)
if key in ('grounds', 'grand'):
    first, separator, _ = log.partition('MECH CMD tp ')
    if separator and re.search(r'Pig Pig\d+ Squeal:', first):
        bad.append('Pig squealed outside range before teleport')
if re.search(r'\b(?:NullReferenceException|InvalidDataException|IOException|ArgumentException)\b', log):
    bad.append('Runtime error reported')
for msg in bad: print('FAIL', msg)
sys.exit(int(bool(bad)))
