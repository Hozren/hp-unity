"""Compare matched, serial runs of the water benchmark with all effects off and on."""
import configparser
import csv
import json
import statistics
import sys
import unittest
from test_water import ROOT
from test_water_menu import KEYS

class WaterComparison(unittest.TestCase):
    def read(self,batch,scene):
        with (batch/(scene+"-profile")/"0.csv").open(encoding="utf-8-sig") as src:
            samples=list(csv.DictReader(src))
        times=[float(r["ms"]) for r in samples]
        self.assertGreaterEqual(sum(times),5999,batch)
        self.assertGreater(min(times),0)
        config=configparser.ConfigParser()
        config.read(batch/(scene+"-profile")/"Game.ini",encoding="utf-8-sig")
        settings=[config.getboolean("HP2.Water",k,fallback=True) for k in KEYS]
        self.assertEqual(len(set(settings)),1,"Only all-on or all-off runs are comparable")
        enabled=settings[0]
        data=json.loads((batch/(scene+"-metrics.json")).read_text())
        self.assertFalse(data["overlap"],batch)
        self.assertAlmostEqual(data["fps"],1000*len(times)/sum(times),places=4)
        self.assertEqual(data["over33"],sum(t>33.33 for t in times))
        self.assertEqual(data["motion"]>3,enabled,batch)
        data["slow_at_s"]=round(sum(times[:times.index(max(times))+1])/1000,3)
        data["prepare"]=statistics.median(float(r["prepare"]) for r in samples)
        print(scene,batch.name,"on" if enabled else "off",*(f"{k}={v:.2f}" for k,v in data.items()))
        return enabled,data

    def test_series(self):
        self.assertGreaterEqual(len(BATCHES),4)
        self.assertEqual(len(set(BATCHES)),len(BATCHES))
        self.assertEqual(len({(p/"build.txt").read_text() for p in BATCHES}),1,"Different builds or test scripts")
        for scene in ("falls","twin","floor"):
            with self.subTest(scene=scene):
                self.assertEqual(len({(p/(scene+".input")).read_text() for p in BATCHES}),1)
                self.assertEqual(len({(p/(scene+".json")).read_text() for p in BATCHES}),1)
                groups=[[],[]]
                for batch in BATCHES:
                    active,data=self.read(batch,scene)
                    groups[active].append(data)
                self.assertGreaterEqual(min(map(len,groups)),2)
                def medians(key):
                    return [statistics.median(row[key] for row in group) for group in groups]
                for metric in ("fps","p95","p99","over33","worst","prepare"):
                    before,after=medians(metric)
                    print(f"{scene} {metric} off={before:.2f} on={after:.2f} delta={after-before:+.2f}")
                off,on=medians("fps")
                self.assertGreaterEqual(on,off*.95)
                for key,margin in (("p95",1.5),("p99",2),("over33",0)):
                    off,on=medians(key)
                    self.assertLessEqual(on,off+margin,key)

if __name__=="__main__":
    BATCHES=[ROOT/"Verification/Water"/name for name in sys.argv[1:]]
    unittest.main(argv=[sys.argv[0]],verbosity=2)
