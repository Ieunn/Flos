extends SceneTree

func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	var path := args[args.find("--capture") + 1]
	var error := change_scene_to_file(ProjectSettings.get_setting("application/run/main_scene"))
	if error != OK:
		quit(error)
		return
	await scene_changed
	# Give the new scene a full simulation and draw cycle before reading the viewport.
	await RenderingServer.frame_post_draw
	await RenderingServer.frame_post_draw
	quit(root.get_texture().get_image().save_png(path))
