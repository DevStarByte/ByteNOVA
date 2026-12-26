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

## Displays
Our screens are aqua on deep teal, in graphite frames, and the lettering leans forward like our name. Citron stays off them: it is too
close to the amber of a caution, and amber and red mean the same in our ships as in everyone's. The cabin light is a shade cooler
than most yards', to keep you awake.

**The split board** sits on the glare shield of both ships, right of the caution strip. No buttons:
- **Left:** a g-dial. The dot shows which way you are being pushed (full scale 6 g), with the total and the peak below it.
- **Right:** a standing-start clock. Come to rest against the station you are near, or in open space, and it reads ARMED. Move off, and
  it notes the time to 50, 150 and 250 m/s, next to your best.
- Docking, a long-range jump, a crash or a change of reference voids the run. Best times are not saved with the game, and
  a co-op crew member sees "SPLITS AT THE HELM ONLY": the clock runs where the ship is flown.

## The mark
`logo.svg` / `logo.png`: two blades leaning forward, with the gap we slip through between them. It is also an S.
- One colour only: citron on teal, white on dark, or black on light.
- Leave a clear margin as wide as one blade. Not smaller than 64 px on a screen or 15 cm on a hull.
- Never stand it upright, mirror it, outline it or close the gap.

The wordmark, model names and race numbers (`wordmark`, `squall`, `courant`, `number_*`) lean at the same angle. They are drawn by
`Tools/skerrow_brand.py`.

## Line-up
The pictures are taken in a preview scene, where the displays are switched off.

### Squall SR-1: single-seat racer
![Squall SR-1, bow](squall_hero.jpg)
![Squall SR-1, stern](squall_stern.jpg)
![Squall SR-1, cabin looking forward](squall_cabin.jpg)

**What it is.** The smallest hull we can put two Slipstreams on: a seat, a suit locker, one cubic metre of luggage and an airlock.

**Who flies it.** Racers, and people who used to be. One seat, no passengers.

**Good at:** leaving, turning, and being somewhere else when the shot arrives. Nothing else we build is as quick.
**Bad at:** everything that takes patience. The hull is thin (360, against 700 for a Kestrel), the tanks are small, one autocannon is all
the argument it has, and it carries no trade worth the name.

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

**The story.** The first Squall was built around a bet. The tug's old crew said nobody would take the Skerrow gap with the drives
lit the whole way; the usual line was to coast the middle and pray. Number 07 went in burning and came out with both forward blades
gone and the pilot laughing on the open channel. We swept the blades further forward, kept the number, and hung the bent
wishbone over the yard door. Pilots still touch it on the way out.

*"If you had time to be scared, you were slow."* (Squall pilots)

**Not in the game yet:** there are no organised races or lap gates (the split board times standing starts only), and the Skerrow gap is a story, not a place on the map. The rows of small
switches on the side consoles are detail only; the seat, displays, access panels, locker, suit locker and airlock work.

### Courant SC-2: fast courier, crew of one or two
![Courant SC-2, bow](courant_hero.jpg)
![Courant SC-2, stern](courant_stern.jpg)
![Courant SC-2, cabin looking forward](courant_cabin.jpg)
![Courant SC-2, secure hold](courant_hold.jpg)

The Squall's nose, cockpit and tail on a longer hull. Behind the pilot: a navigator's station with a window across from it, a bunk,
a galley, a passage past the port airlock, and fifteen numbered safes behind a heavy door.

**What it is.** A racer that learned to carry something. It is for cargo that is small, dear and late.

**Who flies it.** Couriers, alone or in pairs. The second seat can run target lock, operating mode, navigation, power and decoys
while the pilot flies.

**Good at:** short notice. It out-accelerates a Kestrel (3.8 g against 2.9 g) and has a cabin you can stand up in.
**Bad at:** bulk and brawls. Eight cubic metres is not a freighter's hold, the hull is weaker than a Kestrel's (620 against 700), and
one autocannon and a double load of decoys are meant for getting away.

| | |
|---|---|
| Size | 20.9 x 12.4 x 4.2 m |
| Drives | 2 x SV-47 Slipstream, 470 kN each |
| Acceleration | 3.8 g with full tanks |
| Assisted top speed | 300 m/s |
| Turn rates (pitch / yaw / roll) | 58 / 45 / 115 deg/s |
| Propellant | 3,200 kg |
| Hull integrity | 620 |
| Hold | 8 m³ behind its own pressure door |
| Armament | 1 x AC-20 autocannon under the chin, 2 x 16 decoys |
| Crew | 1 or 2, one bunk |

**The story.** Veyra Highport's electronics fab once stood idle for want of a crate of parts that fitted under one arm. The
freighter carrying it was on time; the fab was not willing to wait for on time. A Squall pilot took the job with the crate strapped
where their feet should have been, delivered it, and sent us a one-line complaint: *"Same ship. Room for a crate and a nap."* We put the
Squall's nose and tail on a longer hull and painted 24 on the pods, for the hours in a courier's day. The complaint is framed in the office.

*"Sleep on the way there. You're paid on the way back."* (Courant crews)

**Not in the game yet:**
- The fifteen safes do not open one by one, and there is no courier's seal: the hold is a single 8 m³ bay, reached through the
  hatch in its deck. Its door opens for anyone aboard.
- The loading door on the starboard side is painted on; it does not open.
- The bunk, galley, drawers and the navigator's keyboard and switches are furniture. The navigator's seat and screens are fitted.
- There are no special courier jobs; ordinary delivery contracts are what it flies.
