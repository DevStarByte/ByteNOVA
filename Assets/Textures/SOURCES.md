# Texture sources

All textures here are CC0 (public domain) from ambientCG (https://ambientcg.com), 1K JPG, OpenGL normal maps.
Only the maps a material uses are copied in. The full local library lives outside the repo in
`~/Develop/assets/ambientcg-downloader` (see README; 2K originals in `downloads_2k/`).

| Folder | Used for |
|---|---|
| Scratches003, SurfaceImperfections015 | Scratches and grime on every built surface — `Assets/Materials/surface.gdshader` |
| DiamondPlate008C | Decks — `deck_plate.tres` |
| MetalWalkway010, Fabric030, Leather026, Rubber004, SolarPanel003, Foil002 | Tiled materials named in `Tools/surfaces.py` |
| MetalPlates006, MetalPlates001, DiamondPlate003 | No longer used (replaced by the surface shader) |
| AverlineWalnut | Averline interiors; drawn by our own script (`Tools/averline_common.py`), not from ambientCG |
| Rock050 | Asteroids — `asteroid_rock.tres` |

Import settings: VRAM compressed with mipmaps (3D use); `*_NormalGL.jpg` imported as normal maps.
