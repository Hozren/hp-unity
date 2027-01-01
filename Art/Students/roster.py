"""Sources for the Hogwarts wardrobe. Mesh names are the HPModels export keys."""
from pathlib import Path
import sys
ROOT=Path(__file__).resolve().parents[2]
sys.path[:0]=[str(ROOT/'tools/BlenderHP2'),str(ROOT/'Art/HarryStudio')]
import hp2_import
HOUSES=('Gry','Sly','Huf','Rav')
UNIFORM={
    'ron':0,'hermione':0,'FredWeasley':0,'GeorgeWeasley':0,'Ginny':0,
    'OliverWood':0,'Percy':0,'Crabbe':1,'Draco':1,'Goyle':1,'SlytherinPrefect':1,
    'hp2_genmale1':0,'hp2_genmale2':0,'hp2_genfemale1':0,'hp2_genfemale2':0,
    'TomRiddle':1,'TomRiddleSepia':1,'HagridYoung':0
}
SPECIAL='Beater DracoQuid GeorgeWQuid GinnyLucious GinnyPrivet HarGin HarryAsGoyle HarryDiary HarryIsGoyle HarryToGoyle harryquid hermioneCauldron HermioneInfimary LockHarry moaningmyrtle OliverWoodQuid OliverWoodSnitch QuidPlayerF QuidPlayerM'.split()
def mesh(key):return 'sk'+key+'Mesh'
def bone(o,name):
    return next((b for b in o.parent.data.bones if b.name.lower()=='bip01 '+name.lower()),None)
