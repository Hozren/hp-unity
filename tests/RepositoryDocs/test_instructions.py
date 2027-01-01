"""Check local references and runnable examples in the repository rules."""
import json
from pathlib import Path
import re
import shlex
import unittest


ROOT = Path(__file__).resolve().parents[2]
RULES = (ROOT / "AGENTS.md").read_text(encoding="utf-8-sig")


class RepositoryInstructions(unittest.TestCase):
    def test_local_links_resolve(self):
        for doc in (ROOT / "AGENTS.md", Path(__file__).with_name("README.md"),
                    ROOT / "tests/TextureRoutes/README.md",
                    ROOT / "Verification/Water/README.md",
                    ROOT / "tests/CombatRoutes/README.md",
                    ROOT / "tests/Enemy.Tests/README.md",
                    ROOT / "tests/EnemyRoutes/README.md",
                    ROOT / "tests/GnomeRoutes/README.md",
                    ROOT / "Verification/EnemyRoutes/README.md",
                    ROOT / "Verification/EnemyCoverage/README.md",
                    ROOT / "Verification/RepositoryTests/README.md"):
            links = re.findall(r"\]\(([^)]+)\)", doc.read_text(encoding="utf-8-sig"))
            self.assertTrue(links, f"No references to check in {doc}")
            for link in links:
                if "://" in link or link.startswith("#"):
                    continue
                with self.subTest(document=doc.name, target=link):
                    target = doc.parent / link.split("#")[0]
                    if target.suffix == ".png" and doc.parent.name in {"EnemyCoverage","EnemyRoutes"}:
                        # Route captures stay local. Check the recording command on a clean checkout.
                        route = target.with_name("route.input")
                        self.assertIn("shot " + target.stem, route.read_text().splitlines())
                        if any(target.parent.glob("*.png")):
                            self.assertTrue(target.is_file(), target)
                        continue
                    self.assertTrue(target.exists(), f"Missing {target}")

    def test_dotnet_examples_resolve_to_one_project(self):
        examples = re.findall(r"`dotnet test (tests/[^ `]+)`", RULES)
        self.assertTrue(examples, "No dotnet test example")
        for path in examples:
            with self.subTest(path=path):
                projects = list((ROOT / path).glob("*.csproj"))
                self.assertEqual(len(projects), 1, f"Found {projects} in {path}")

    def test_game_examples_select_existing_inputs(self):
        examples = re.findall(r"`(python tests/[^\n`]+ --only [^\n`]+)`", RULES)
        self.assertTrue(examples, "No example selecting an individual game test")
        for command in examples:
            _, runner, _, *names = shlex.split(command)
            entry = ROOT / runner
            self.assertTrue(entry.is_file(), f"Missing {entry}")
            cases = json.loads(entry.with_name("cases.json").read_text(encoding="utf-8"))
            self.assertTrue(names, command)
            for name in names:
                with self.subTest(command=command, name=name):
                    self.assertIn(name, cases)
                    route = entry.with_name(name + ".input")
                    self.assertTrue(route.read_text(encoding="utf-8-sig").strip(), f"Empty {route}")

    def test_documented_unittest_target_exists(self):
        readme = Path(__file__).with_name("README.md").read_text(encoding="utf-8")
        examples = re.findall(r"^python -m unittest (test_\w+\.\w+\.\w+)$", readme, re.M)
        self.assertTrue(examples, "No individual unittest example")
        for name in examples:
            suite = unittest.defaultTestLoader.loadTestsFromName(name)
            self.assertEqual(suite.countTestCases(), 1)
            self.assertIsInstance(next(iter(suite)), RepositoryInstructions)
