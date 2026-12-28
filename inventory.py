from pathlib import Path
import csv, re, subprocess, struct
from collections import Counter, defaultdict
work = Path(__file__).resolve().parent
root = work.parent / "hp2_orig"
def save(name, header, rows):
    with (work / (name+".csv")).open("w", encoding="utf-8-sig", newline="") as f:
        w = csv.writer(f)
        w.writerow(header)
        w.writerows(rows)
files = sorted(p for p in root.rglob("*") if p.is_file())
save("files", ["path","bytes"], ((p.relative_to(root),p.stat().st_size) for p in files))
rows, packages, maps, classes = [], [], [], []
usage = defaultdict(Counter)
for p in files:
    with p.open("rb") as f:
        h = f.read(36)
    if h[:4] != bytes.fromhex("c1832a9e") or p.suffix.lower()==".bak":
        continue
    version, licensee = struct.unpack_from("<HH",h,4)
    expected = struct.unpack_from("<I",h,20)[0]
    rel = p.relative_to(root).as_posix()
    proc = subprocess.run([work.parent/"tools/umodel/umodel_64.exe","-list",p],capture_output=True)
    records = re.findall(r"^\s*(\d+)\s+[0-9a-f]+\s+[0-9a-f]+\s+(\S+)\s+([^\r\n]+)",proc.stdout.decode("cp1252","replace"),re.I|re.M)
    packages.append((rel,version,expected,len(records)))
    rows.extend((rel,*r) for r in records)
    if p.suffix.lower()==".unr":
        counts = Counter(r[1] for r in records)
        maps.extend((p.stem,k,v) for k,v in sorted(counts.items()))
        for k,v in counts.items(): usage[k.lower()][p.stem]=v
    if p.parent==root/"System":
        classes.extend((rel,n.strip()) for _,k,n in records if k=="Class")
save("packages",["package","version","expected","indexed"],packages)
save("exports",["package","index","type","name"],rows)
save("map_objects",["map","class","count"],maps)
save("classes",["package","class","maps_with_instances"],((p,n," | ".join(sorted(usage[n.lower()]))) for p,n in classes))
print(len(files),len(rows),len(classes),len(set(m[0] for m in maps)),[(p,e,i) for p,v,e,i in packages if e!=i][:40])
groups = {
    "Заклинания и атаки": r"spell|flipendo|spongify|alohomora|diffindo|skurge|rictusempra|lumos|expelliarmus|mimblewimble",
    "Персонажи и связанные классы": r"harry|hermione|weasley|^ron|dobby|lockhart|snape|mcgonagall|dumbledore|hagrid|malfoy|goyle|crabbe|student|prefect|ginny|sprout|myrtle|filch|peeves|percy|riddle",
    "Враги и связанные классы": r"gnome|spider|aragog|basilisk|firecrab|snail|tentacula|pixie|imp$|bowtruckle|ectoplasm",
    "Предметы и интерактивные объекты": r"chest|card|bean|potion|cauldron|door|switch|platform|book|frog|star|pickup|mover",
}
def family(n):
    if re.fullmatch(r"Duel\d+",n): return "Дуэль"
    for prefix,label in [("Adv","Приключение"),("Ch","Испытание"),("Quidditch","Квиддич")]:
        if n.startswith(prefix): return label
    if "hub" in n.lower(): return "Хаб"
    return "Другие карты"
with (work/"CAMPAIGN.md").open("w",encoding="utf-8") as f:
    print("# Карты кампании и сопутствующие карты\n\nГруппы определены по именам. Порядок внутри группы алфавитный. Количество экспортов включает внутренние объекты уровня.\n\n| Группа | Карта | Экспорты | Типы объектов |\n|---|---|---:|---:|",file=f)
    for path,_,_,count in sorted(packages,key=lambda x:(family(Path(x[0]).stem),x[0])):
        if path.startswith("Maps/"):
            name=Path(path).stem
            print(f"| {family(name)} | {name} | {count} | {sum(m[0]==name for m in maps)} |",file=f)
with (work/"GAMEPLAY.md").open("w",encoding="utf-8") as f:
    print("# Игровые классы\n\nТематический указатель по именам. В группы попадают также эффекты, триггеры и варианты одного героя. Полный перечень классов находится в classes.csv. Пустая привязка означает, что в экспортах карт отсутствует экземпляр с этим точным именем типа. Класс также может создаваться во время игры. Реакции порта на Люмос для светильников открытого огня (свечи, факелы, бра, люстры, камины) описаны в [отчёте о расширении](Verification/LumosFixtureRollout/README.md): это перенос поведения, а не новые классы карт.",file=f)
    for label,pattern in groups.items():
        print(f"\n## {label}\n\n| Класс | Карты с экземплярами |\n|---|---|",file=f)
        for path,n in sorted(classes,key=lambda r:r[1].lower()):
            if Path(path).stem.lower() in ("hgame","hprops") and re.search(pattern,n,re.I):
                print(f"| {n} | {', '.join(sorted(usage[n.lower()])) or '—'} |",file=f)
