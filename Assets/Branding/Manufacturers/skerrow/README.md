# Skerrow Speedworks

*Slip through.*

## Who we are
We began as three mechanics on a ring-ice tug in the Halden system, betting our wages on who could thread the Skerrow gap
fastest. The tug lost. So we took its engines off, hung them on wishbones either side of the thinnest pressure hull we could
seal, and have not been beaten through the gap since. Couriers noticed. Now half our yard builds racers and the other half
builds ships for people who are paid by the minute.

## How we draw a ship
Look at the silhouette from 500 m. If it is ours, you will see:
1. **A needle.** One slim hull, smooth from boom to tail, with the canopy cut from the same curve. Nothing is bolted on top.
2. **Daylight.** The engines never touch the hull. They ride on wishbones, and you can see stars between.
3. **Blades that lean forward.** Every fin, arm and radiator is swept towards where you are going.

We make no secret of what that costs. There is little armour, little room and little propellant. Buy a Halden if you want to be
hit; buy one of ours if you do not.

## Colours
| Name | Hex | Where |
|---|---|---|
| Channel teal | `#0E6675` | hull |
| Spray white | `#E8EBE6` | nose, blade tips, flank blade |
| Marker citron | `#D9E021` | edges, hatches, anything a hand should find |
| Slip graphite | `#404245` | belly, spine, arms, cockpit |
| Cabin pale | `#9EA6A6` | cabin walls, with teal quilting |

Hull white and marker citron in the lettering files are `#E9EAE6` and `#D8E021`.

## The mark
`logo.svg` / `logo.png`: two blades leaning forward, with the gap we slip through between them. It is also an S.
- One colour only: citron on teal, white on dark, or black on light.
- Leave a clear margin as wide as one blade. Not smaller than 64 px on a screen or 15 cm on a hull.
- Never stand it upright, mirror it, outline it or close the gap.

The wordmark, model names and race numbers (`wordmark`, `squall`, `courant`, `number_*`) lean at the same angle. They are drawn by
`Tools/skerrow_brand.py`.

## Line-up

### Squall SR-1: single-seat racer
![Squall SR-1, bow](squall_hero.jpg)
![Squall SR-1, stern](squall_stern.jpg)

| | |
|---|---|
| Size | 15.9 x 9.8 x 4.0 m |
| Drives | 2 x SV-33 Slipstream, 330 kN each |
| Acceleration | 4.7 g with full tanks |
| Assisted top speed | 340 m/s |
| Turn rates (pitch / yaw / roll) | 80 / 60 / 160 deg/s |
| Propellant | 1,400 kg |
| Hull integrity | 360 |
| Hold | 1 m³ cabin locker |
| Armament | 1 x AC-20 autocannon under the chin, 16 decoys |
| Crew | 1 |

### Courant SC-2: fast courier, crew of one or two
![Courant SC-2, bow](courant_hero.jpg)
![Courant SC-2, stern](courant_stern.jpg)
![Courant SC-2, secure hold](courant_hold.jpg)

The Squall's nose, cockpit and tail on a longer hull. Behind the pilot: a navigator's station with a window across from it, a bunk,
a galley, a passage past the port airlock, and fifteen numbered safes behind a sealed door.

| | |
|---|---|
| Size | 20.9 x 12.4 x 4.2 m |
| Drives | 2 x SV-47 Slipstream, 470 kN each |
| Acceleration | 3.8 g with full tanks |
| Assisted top speed | 300 m/s |
| Turn rates (pitch / yaw / roll) | 58 / 45 / 115 deg/s |
| Propellant | 3,200 kg |
| Hull integrity | 620 |
| Hold | 8 m³, sealed |
| Armament | 1 x AC-20 autocannon under the chin, 2 x 16 decoys |
| Crew | 1 or 2, one bunk |
