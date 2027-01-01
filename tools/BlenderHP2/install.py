"""Install the HP2 File > Import entry into the current Blender user profile."""
from pathlib import Path
import bpy
import addon_utils

source = Path(__file__).resolve().with_name("hp2_import.py")
if not (source.parent / "bin/Release/net9.0/Reader.dll").exists():
    raise RuntimeError("Build tools/BlenderHP2 in Release mode first")
addons = Path(bpy.utils.user_resource("SCRIPTS", path="addons", create=True))
target = addons / "hp2_campaign_import.py"
target.write_text(f'''bl_info = {{
    "name": "HP2 Campaign Import",
    "author": "HP2 Campaign",
    "version": (1, 0, 0),
    "blender": (4, 5, 0),
    "category": "Import-Export",
    "location": "File > Import",
}}
import importlib.util
_spec = importlib.util.spec_from_file_location("hp2_import", {str(source)!r})
_plugin = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_plugin)
register = _plugin.register
unregister = _plugin.unregister
''', encoding="utf8")
bpy.utils.refresh_script_paths()
if not addon_utils.enable(target.stem, default_set=True):
    raise RuntimeError("Could not enable HP2 import")
bpy.ops.wm.save_userpref()
print("Installed", target)
