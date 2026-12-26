"""Import an asset and report the object paths returned by Unreal Engine."""
import json
from pathlib import Path

import unreal

_, _, params = unreal.SystemLibrary.parse_command_line(unreal.SystemLibrary.get_command_line())
task = unreal.AssetImportTask()
task.filename = params["FlosFile"]
task.destination_path = params["FlosFolder"]
task.automated = True
task.replace_existing = True
task.save = True
unreal.AssetToolsHelpers.get_asset_tools().import_asset_tasks([task])
Path(params["FlosReport"]).write_text(json.dumps(sorted(task.imported_object_paths), indent=2), encoding="utf-8")
