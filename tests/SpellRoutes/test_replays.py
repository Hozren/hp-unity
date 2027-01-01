"""Acceptance checks for recorded Windows runs. Set HP2_SPELL_BATCHES to batch names."""
import csv
import os
import unittest

import run


BASE = run.ROOT / 'Verification/SpellRoutes'
BATCHES = [BASE / name for name in os.getenv('HP2_SPELL_BATCHES', '').split()]


@unittest.skipUnless(BATCHES, 'Set HP2_SPELL_BATCHES to compare Windows results')
class Repeatability(unittest.TestCase):
    def test_two_independent_runs_per_case(self):
        self.assertEqual(len(BATCHES), len(set(BATCHES)))
        builds = {(b/'sha256.json').read_text() for b in BATCHES}
        stamps = {(b/'build.txt').read_text() for b in BATCHES}
        self.assertEqual(len(builds), 1, 'different player binaries')
        self.assertEqual(len(stamps), 1, 'different player timestamps')
        rows = []
        for name, case in run.CASES.items():
            matches = []
            for batch in BATCHES:
                folder = run.ROUTES/(batch.name+'-'+name)
                source = folder/'route.input'
                if not source.exists() or source.read_text() != run.route(case):
                    continue
                if not (folder/'exit.txt').exists():
                    continue
                _, status, reason = run.assess(batch, name)
                if status == 'PASS':
                    # Negative control: an accepted launch without the reaction must fail.
                    log = (folder/'player.log').read_text(encoding='utf-8', errors='replace')
                    effect = 'LUMOSFIX STATE' if case['spell'] == 4 else run.effects(case)
                    self.assertTrue(run.check(case, log.replace(effect, 'REMOVED')), name)
                matches.append((folder, status, reason))
            with self.subTest(case=name):
                self.assertEqual(len(matches), 2, f'{len(matches)} matching completed runs for {name}')
                for folder, status, reason in matches:
                    rows.append((name, folder.name, status, reason))
                self.assertEqual([m[1] for m in matches], ['PASS', 'PASS'],
                                 ' / '.join(m[2] for m in matches))
        if os.getenv('HP2_WRITE_SPELL_REPORT') == '1':
            with (BASE/'comparison.csv').open('w', newline='', encoding='utf8') as f:
                out = csv.writer(f, lineterminator='\n')
                out.writerow(['case','run','status','reason'])
                out.writerows(rows)
            with (BASE/'evidence.md').open('w', encoding='utf8', newline='\n') as f:
                f.write('# Журналы и локальные кадры по сценариям\n\n')
                f.write('| Сценарий | Прогон | Результат | Последний кадр |\n|---|---|---|---|\n')
                for name, folder, status, reason in rows:
                    path = run.ROUTES/folder
                    shots = [s.split()[1] for s in (path/'route.input').read_text().splitlines()
                             if s.startswith('shot ')]
                    shot = next((x for x in reversed(shots) if (path/(x+'.png')).exists()), None)
                    frame = f'[PNG](../Routes/{folder}/{shot}.png)' if shot else 'Нет кадра'
                    f.write(f'| {name} | [{folder.split("-")[2]}](../Routes/{folder}/player.log) '
                            f'| {status} {reason} | {frame} |\n')
        passed = sum(r[2]=='PASS' for r in rows)
        print(f'{passed}/{len(rows)} individual passes, {len(rows)//2} pairs')
