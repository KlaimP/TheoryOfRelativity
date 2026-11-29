@tool
extends Node3D
## Alien mineral planet: feeds the sun direction to the atmosphere, puts the glowing
## crystal shader on the mineral and adds a light in the crater.
## `sun` can be a DirectionalLight3D (direction = its -Z) or any Node3D at the light source's position.
## If empty, a node named `sun_name` is looked up in the current scene. Here the "sun" is the black hole:
## its accretion disk is the main light of this planet.

const CRYSTAL_SHADER := preload("res://alien_planet/crystal.gdshader")

@export var sun: Node3D
@export var sun_name: String = "BlackHole"
@export var mineral_light_energy: float = 4.0
## The game computes gravity itself (CelestialBody / GravitySystem), so the Area3D gravity is off by default.
@export var use_area_gravity: bool = false

@onready var _atmo: MeshInstance3D = $Atmosphere
var _last_dir := Vector3.ZERO


func _ready() -> void:
	var field := get_node_or_null("GravityField") as Area3D
	if field and not use_area_gravity and not Engine.is_editor_hint():
		field.gravity_space_override = Area3D.SPACE_OVERRIDE_DISABLED
		field.monitorable = false
		field.collision_layer = 0  # also keeps it out of the interaction ray
	var mat := ShaderMaterial.new()
	mat.shader = CRYSTAL_SHADER
	_apply_crystal(self, mat)
	var spot := find_child("MineralSpot", true, false) as Node3D
	if spot and not spot.has_node("MineralLight"):
		var light := OmniLight3D.new()
		light.name = "MineralLight"
		light.light_color = Color(0.3, 0.9, 1.0)
		light.light_energy = mineral_light_energy
		light.omni_range = 22.0
		light.position = Vector3(0.0, 3.0, 0.0)
		spot.add_child(light)


## All harvestable mineral pieces. Remove one with queue_free() when the player mines it.
func get_mineral_shards() -> Array[Node]:
	var group := find_child("MineralShards", true, false)
	if group:
		return group.get_children()
	var none: Array[Node] = []
	return none


func _apply_crystal(node: Node, mat: ShaderMaterial) -> void:
	for child in node.get_children():
		if child is MeshInstance3D and String(child.name).begins_with("Mineral_"):
			(child as MeshInstance3D).material_override = mat
		_apply_crystal(child, mat)


func _process(_delta: float) -> void:
	if sun == null and not Engine.is_editor_hint() and sun_name != "":
		var scene := get_tree().current_scene
		if scene:
			sun = scene.find_child(sun_name, true, false) as Node3D
	if sun and _atmo:
		var to_sun: Vector3
		if sun is DirectionalLight3D:
			to_sun = sun.global_basis.z.normalized()  # a DirectionalLight3D shines along its -Z
		else:
			to_sun = (sun.global_position - global_position).normalized()  # a light source at its position
		if not to_sun.is_equal_approx(_last_dir):
			_last_dir = to_sun
			var m := _atmo.material_override as ShaderMaterial
			if m:
				m.set_shader_parameter("sun_direction", to_sun)
