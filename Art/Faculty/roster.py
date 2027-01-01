from pathlib import Path
import sys
ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/'tools/BlenderHP2'))
import hp2_import
NAMES='ProfDumbledore ProfMcGonagall ProfSnape ProfLockhart ProfFlitwick ProfSprout Hagrid Filch madamepomfrey LuciousMalfoy dumbledore'.split()
WOMEN={'ProfMcGonagall','ProfSprout','madamepomfrey'}
def mesh(key):return 'sk'+key+'Mesh'
def joint(o,n):
    return next(b for b in o.parent.data.bones if b.name.lower()=='bip01 '+n.lower())
