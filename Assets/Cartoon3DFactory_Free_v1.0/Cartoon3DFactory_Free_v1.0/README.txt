==========================================================
  CARTOON 3D FACTORY  -  FREE VERSION  v1.0
  Animated modular conveyor belts and factory props  by Harning
==========================================================

Thank you for downloading! 13 free low-poly 3D props from Cartoon
3D Factory in a chunky cartoon style with a built-in outline - four belt
pieces that really run, some goods to send down the line and a few
helpers. Use them as .glb in any engine, or open this folder in Godot 4
for a demo.

FOLDERS
  Models/<group>/<name>.glb     13 props with outline, game-ready
      belts (4), goods (5), storage (1), decor (2), room (1)
  Thumbnails/<group>/           a 256 px preview picture of every prop
  project.godot, demo/          this folder is a Godot 4 project (made and tested
                                with 4.6): open it and press Play for a small
                                running belt line built from the free props

THE FREE PROPS
  Belts:    straight, curve left, curve right, end stop
  Goods:    wooden crate, cardboard box, small gear, iron ore, iron ingot
  Storage:  pallet
  Decor:    safety cone, warning sign
  Room:     floor tile (2 m grid)

THE BELTS
- Belts sit on a 1 m grid: one piece fills one 1 x 1 m tile, goods travel
  from the back (-Z) to the front (+Z), the belt surface is at 0.45 m.
  Curve left leaves the tile on its +X side, curve right on its -X side.
- Every belt has ONE looping animation, "run_loop" (2 s). Play it and a
  row of pieces runs as one belt at 1 m/s. In Godot:
  piece.get_node("AnimationPlayer").play("run_loop") - see
  demo/free_factory.gd, which also moves the goods along the belt.

TIPS
- Models are in metres, origin at the bottom centre, front facing +Z.
- Floor tiles are 2 x 2 m and 4 cm thick (place them at y = -0.04).
- The outline is part of the mesh (an inverted shell): it needs back-face
  culling, which every engine uses by default.
- All props share one small palette texture (embedded in each .glb).
- The baked soft shading is in the vertex colours (glTF COLOR_0).

THE FULL VERSION
  Cartoon 3D Factory has 114 props: raised belts, ramps, splitters,
  mergers, a crossing, scanner, paint station, pusher, gate arm, weigher,
  chute, turntable and more belt pieces, 22 machines with moving parts
  (assembler, furnace, stamping press, drill rig, robot arm, packer, ...),
  ores, ingots, gears, boxes and other goods, a warehouse with racks, silo,
  pallet jack and forklift, safety decor, a factory hall kit with walls,
  shutters, stairs, catwalks and pipes, every prop also without outline,
  everything as .fbx too, and the Godot project with the scripts and a full
  running demo factory by day and at night.
  https://harning.itch.io/cartoon-3d-factory

Questions: please write a comment on the itch.io page.

Have fun with your factory!  -  Harning
