"""Check that each isolated scenario still corresponds to its archived input."""
import re
import unittest

from run import CASES, ROOT, route


class ArchiveEvidence(unittest.TestCase):
    def test_archive_matches_frozen_scenarios(self):
        self.assertEqual(len(CASES), 50)
        keys = {(c['map'], c['target'].lower()) for c in CASES.values()}
        self.assertEqual(len(keys), len(CASES))
        for name, case in CASES.items():
            with self.subTest(name=name):
                source = ROOT / case['source']
                original = source.read_text(encoding='utf-8-sig')
                log = source.with_name('player.log').read_text(encoding='utf-8-sig', errors='replace')
                target = case['target']
                self.assertIn(f"MECH MAP {case['map']}.unr state={case['state']}", log.splitlines())
                if 'actions' in case:
                    self.assertIn('\n'.join(case['actions']), original)
                    self.assertEqual(case['actions'].count('aimrelease'), 2)
                    self.assertEqual(case['actions'].count('lumosfixtures '+target), 3)
                else:
                    self.assertEqual(original.splitlines()[case['index']].strip(), 'aim '+target)
                    point = ', '.join(case['origin'].split())
                    self.assertIn(f'MECH CMD aim {target} pos=({point})', log)
                    self.assertIn(f"Scripted spell {case['spell']} aimed at {target}".lower(), log.lower())
                    self.assertIn(f'MECH AIM {target} hit=True', log)

    def test_required_triggers_preserved(self):
        for name, case in CASES.items():
            with self.subTest(name=name):
                if 'index' not in case:
                    continue
                src = (ROOT / case['source']).read_text(encoding='utf-8-sig')
                commands = src.splitlines()
                shot = 'aim '+case['target']
                last = max(i for i, line in enumerate(commands) if line.strip() == shot)
                for command in commands[:last]:
                    if command.startswith('trigger '):
                        self.assertIn(command, route(case).splitlines())

    def test_documentation_links(self):
        for doc in ('tests/SpellRoutes/README.md', 'Verification/SpellRoutes/README.md'):
            path = ROOT / doc
            for link in re.findall(r'\]\(([^)]+)\)', path.read_text(encoding='utf-8-sig')):
                with self.subTest(page=doc, link=link):
                    self.assertTrue((path.parent / link).exists(), link)
