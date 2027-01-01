"""Run the Windows cases serially. Keep all logs, even for a failed child test."""
import os,subprocess,sys,time,unittest
from datetime import datetime
from test_steps import DATA,KEYS,ROOT

OUT=ROOT/'Verification/Tuning'
class Tuning(unittest.TestCase):
    def setUp(self):
        self.version=(DATA/'build-time.txt').read_text().strip()
        self.batch=OUT/datetime.now().strftime('suite-%m%d-%H%M%S-%f')
        self.batch.mkdir(parents=True)
        (self.batch/'build.txt').write_text(self.version)
        print(self.batch,flush=True)

    def check(self,label,test,*cases,**options):
        self.assertEqual(self.version,(DATA/'build-time.txt').read_text().strip())
        # A second copy of the player changes the frame-time distribution.
        if label.startswith('mode') or label in ('views','stairs','defaults'):
            deadline=time.monotonic()+600
            quiet=time.monotonic()
            while True:
                active=b'campaign.exe' in subprocess.check_output(
                    ['tasklist','/FI','IMAGENAME eq Campaign.exe','/NH']).lower()
                if active: quiet=time.monotonic()
                if not active and (label!='stairs' or time.monotonic()-quiet>=35): break
                self.assertLess(time.monotonic(),deadline,'Another player is still running')
                time.sleep(4)
        env=dict(os.environ)
        for key in ['HP2_TEST_TUNING','HP2_LIGHT_MAPS','HP2_TEST_SCALE','HP2_TEST_PORTALS','HP2_MASK','HP2_STEP']:
            env.pop(key,None)
        env.update(options)
        log=self.batch/(label+'.txt')
        print(label,flush=True)
        with log.open('w') as out:
            result=subprocess.run([sys.executable,'tests/'+test+'.py',*cases,'-v'],env=env,cwd=ROOT,
                stdout=out,stderr=subprocess.STDOUT)
        text=log.read_text(errors='replace')
        self.assertEqual(result.returncode,0,text[-1700:])
        self.assertIn('OK',text)
        self.assertEqual(self.version,(DATA/'build-time.txt').read_text().strip())
        (self.batch/(label+'.ok')).touch()

    def test_modes(self):
        for mask in [0]+[1<<i for i in range(len(KEYS))]+[2**len(KEYS)-1]:
            with self.subTest(mask=mask):
                self.check('mode'+str(mask),'Performance/test_steps',HP2_MASK=str(mask),HP2_STEP='releasem'+str(mask))

    def test_revisit(self):
        self.check('revisit','Performance/test_return')

    def test_defaults(self):
        self.check('defaults','Performance/test_steps')

    def test_cache_repeat(self):
        self.check('modeCache','Performance/test_steps',HP2_MASK='512',HP2_STEP='cacheRepeat')

    def test_settings(self):
        self.check('settings','Performance/test_switches')

    def test_graphics(self):
        for label,path in [('finish','HarryStudio/test_finish'),('soft','CampaignLighting/test_soft')]:
            with self.subTest(label=label):
                self.check(label,path,HP2_TEST_TUNING='1')

    def test_stairs(self):
        for script,case in [('test_light','Trial.test_grand'),('test_quality','LightingQuality.test_grand'),
                            ('test_switches','Switches.test_grand'),('test_grand_details',None),
                            ('test_local_shadows',None),('test_bounce',None)]:
            with self.subTest(script=script):
                self.check(script,'LightingTrial/'+script,*([case] if case else []))

    def test_speed(self):
        self.check('stairs','LightingTrial/test_performance','Performance.test_grand')

    def test_maps(self):
        self.check('maps','CampaignLighting/test_maps',HP2_TEST_TUNING='1')

    def test_views(self):
        self.check('views','CampaignLighting/test_timings')

if __name__=='__main__':unittest.main(verbosity=2)
