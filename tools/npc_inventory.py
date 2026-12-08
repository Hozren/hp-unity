"""Build the NPC class index from the local HP2 packages and static map inventory."""

import csv
import re
from collections import defaultdict
from pathlib import Path

CAMPAIGN = Path(__file__).resolve().parents[1]
SYSTEM = CAMPAIGN.parent / "hp2_orig" / "System"
DECLARATION = re.compile(
    rb"(?im)^[ \t]*class[ \t]+(\w+)\s+(?:extends|expands)\s+(?:\w+\.)?(\w+)"
)
CONTACT_HANDLER = re.compile(
    rb"(?im)^[ \t]*(?:event|function)\s+(Bump|Touch|UnTouch|DoBumpLine)\s*\("
)

# HPawn is also the base of furniture, pickups and invisible markers. HChar
# selects characters; these additional classes participate in their behavior.
DEPENDENCIES = {
    "hpawn": "Базовый класс NPC и объектов",
    "creaturegenerator": "Появление NPC",
    "despawner": "Удаление NPC",
    "patrolpoint": "Маршрут NPC",
    "triggersetbasecharonpatrolpath": "Маршрут NPC",
    "reroutepatrolpointtrigger": "Маршрут NPC",
    "m212bumplinestrigger": "Реплики при контакте (M212)",
    "vendormanager": "Торговля",
    "vendornimbusbroom": "Торговля",
    "duelvendor": "Торговля и дуэли",
    "dueltrigger": "Дуэли",
    "qarmor": "Товар торговца",
    "wiggentreebark": "Товар торговца",
    "flobberwormmucus": "Товар торговца",
    "statusitemjellybeans": "Валюта торговцев",
    "statusgroupwizardcards": "Коллекция карточек",
    "statusitembronzecards": "Коллекция карточек",
    "statusitemsilvercards": "Коллекция карточек",
    "chocolatefrog": "Животное и предмет",
    "quidditchpawn": "Квиддич",
}
ANIMALS = {
    "basilisk", "dracosnake", "fawkes", "fireflyactor", "hedwig",
    "mrsnorris", "norrispetrified", "pig", "snake", "spider", "youngaragog",
}
ENCOUNTERS = {
    "aragog", "baseboss", "bowtruckle", "cornishpixie", "doxie1", "ectoplasma",
    "firecrab", "gnome", "horklumps", "imp", "orangesnail", "spikyplant",
    "tentacula", "whompingwillow",
}


def read_csv(name):
    with (CAMPAIGN / name).open(encoding="utf-8-sig", newline="") as source:
        return list(csv.DictReader(source))


def main():
    locations = defaultdict(list)
    for row in read_csv("map_objects.csv"):
        locations[row["class"].casefold()].append((row["map"], int(row["count"])))

    class_rows = [
        row for row in read_csv("classes.csv")
        if Path(row["package"]).parent.as_posix() == "System"
    ]
    symbols = {row["class"].casefold(): row["class"] for row in class_rows}
    packages = defaultdict(set)
    for row in class_rows:
        packages[row["package"]].add(row["class"].casefold())

    definitions = {}
    for package, names in packages.items():
        data = (SYSTEM / Path(package).name).read_bytes()
        for declaration in DECLARATION.finditer(data):
            key = declaration[1].decode("ascii").casefold()
            if key not in names:
                continue
            end = data.find(b"\0", declaration.end())
            if end < 0:
                continue
            definitions[key] = (
                package, declaration[2].decode("ascii"), declaration.start(),
                CONTACT_HANDLER.findall(data[declaration.end():end]),
            )

    def ancestors(key):
        chain = []
        while key in definitions and key not in chain:
            chain.append(key)
            key = definitions[key][1].casefold()
        return chain

    indexed = {}
    with (CAMPAIGN / "npc_classes.csv").open("w", encoding="utf-8-sig", newline="") as output:
        writer = csv.writer(output)
        writer.writerow([
            "class", "parent", "group", "map_export_count", "map_exports",
            "own_contact_handlers", "source_package", "source_offset",
        ])
        for key in sorted(definitions):
            chain = ancestors(key)
            if ("hchar" not in chain and key not in DEPENDENCIES
                    and "quidditchpawn" not in chain):
                continue
            if key in DEPENDENCIES:
                group = DEPENDENCIES[key]
            elif any(item in ANIMALS for item in chain):
                group = "Животное"
            elif any(item in ENCOUNTERS for item in chain):
                group = "Противник и опасное существо"
            elif "quidditchplayer" in chain or "quidditchpawn" in chain:
                group = "Квиддич"
            else:
                group = "Персонаж"
            package, parent, offset, handlers = definitions[key]
            placed = locations[key]
            indexed[key] = (symbols[key], group)
            writer.writerow([
                symbols[key], symbols.get(parent.casefold(), parent), group,
                sum(count for _, count in placed),
                " | ".join(f"{name} ({count})" for name, count in placed),
                " | ".join(sorted({handler.decode("ascii") for handler in handlers})),
                package, f"0x{offset:X}",
            ])

    with (CAMPAIGN / "exports.csv").open(encoding="utf-8-sig", newline="") as exports, (
        CAMPAIGN / "npc_map_exports.csv"
    ).open("w", encoding="utf-8-sig", newline="") as output:
        writer = csv.writer(output)
        writer.writerow(["map", "export_index", "object", "class", "group"])
        for row in csv.DictReader(exports):
            package = Path(row["package"])
            if package.parent.as_posix() != "Maps" or package.suffix.casefold() != ".unr":
                continue
            entry = indexed.get(row["type"].casefold())
            if entry is not None:
                writer.writerow([package.stem, row["index"], row["name"], *entry])


if __name__ == "__main__":
    main()
