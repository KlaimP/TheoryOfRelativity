@tool
extends Node3D
## Home planet: passes the sun direction to the atmosphere shader and slowly turns the clouds.
## `sun` can be a DirectionalLight3D (direction = its -Z) or any Node3D at the sun's position
## (e.g. the OmniLight3D "SunLight" of the main scene). If empty, a node named "SunLight" is looked up.

@export var sun: Node3D
@export var cloud_speed_deg: float = 0.8  ## cloud rotation, degrees per second
## The game computes gravity itself (CelestialBody / GravitySystem), so the Area3D gravity is off by default.
@export var use_area_gravity: bool = false

@onready var _atmo: MeshInstance3D = $Atmosphere
var _clouds: Node3D
var _last_dir := Vector3.ZERO


func _ready() -> void:
	_clouds = find_child("Clouds", true, false) as Node3D
	var field := get_node_or_null("GravityField") as Area3D
	if field and not use_area_gravity and not Engine.is_editor_hint():
		field.gravity_space_override = Area3D.SPACE_OVERRIDE_DISABLED
		field.monitorable = false
		field.collision_layer = 0  # also keeps it out of the interaction ray


func _process(delta: float) -> void:
	if sun == null and not Engine.is_editor_hint():
		var scene := get_tree().current_scene
		if scene:
			sun = scene.find_child("SunLight", true, false) as Node3D
	if sun and _atmo:
		var to_sun: Vector3
		if sun is DirectionalLight3D:
			to_sun = sun.global_basis.z.normalized()  # a DirectionalLight3D shines along its -Z
		else:
			to_sun = (sun.global_position - global_position).normalized()  # a light at the sun's position
		if not to_sun.is_equal_approx(_last_dir):
			_last_dir = to_sun
			var m := _atmo.material_override as ShaderMaterial
			if m:
				m.set_shader_parameter("sun_direction", to_sun)
	if _clouds and not Engine.is_editor_hint():
		_clouds.rotate_object_local(Vector3.UP, deg_to_rad(cloud_speed_deg) * delta)
