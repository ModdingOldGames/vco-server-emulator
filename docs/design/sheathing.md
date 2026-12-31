# Putting the weapons away (Z)

The 2026-12-27 design began on sheathing-1227 with blades at the hips. The local two-weapons branch adds simultaneous paired grips, side pistols and two-handed shoulder draws. Marks: **[owner]** decided, **[coordinator]** decided 2026-12-27 for the owner's review, **[fact]** read in
the code or the player's 0.70 files, **[proposal]** mine and not objected to. Built on `OffhandArm` (client) and docs/design/dual-wielding.md.

**[owner, 2026-12-27]** "also I want the 'z' button to sheath the weapons like in world of warcraft - weapons should be held on the opposite sides
of the body in relation to the hand that wields them. The two haned weapons should be held on the back."

## Interruptions and changes of weapon on two-weapons

Client 12abc8ba includes 7d00ed9e, 3d7b938b and 089730ef. The isolated player
ran 20 takes of 96 frames on the usual male rig with two swords or two pistols.
A hit with weapons away left both away. A hit early in the draw delayed both
grips until frame 24 for swords and 21 for pistols. A hit during the return
delayed both releases until frame 40. Reversing Z before contact left both
weapons on the hips. Normal attacks three and six interrupted a draw and took
both weapons on the trigger frame. Offline checks include 120 interruption
cases at 30, 60 and 120 Hz. See the later chair and equipment measurements below.

The following times come from our arm files and rate settings. They describe the
intended animation clock before rounding to the rendered frame. The 16 hip
variants cover each arm with blade or pistol, both rigs and both movement sets.
The four back variants cover both rigs and sets.

| Place | Hand takes grip | Hand releases grip on return | Full movement in either direction |
|---|---:|---:|---:|
| Hip | 0.222 s | 0.667 s | 0.933 s |
| Back | 0.311 s | 0.667 s | 1.022 s |

Both arms decide whether to continue before advancing their clip. Reversing Z
retraces a supported stroke. Missing reach data falls back to cancellation. A wound leaves the attachment where it is until the
reaction ends. An accepted attack discards the previous local Z prediction and
takes both weapons immediately. A fall keeps the current attachment.
A jump or swim clip releases the arms. The installed 0.70 mainman and mainwoman
lists contain swimming0, swimming9 and swimming11 in the usual set only.
Neither set lists a jump clip. The name check alone cannot prove a jump in play.

A settled chair or bench lets the player use Z. During entry and exit the hands
brace against the thighs. Floor sitting still hides hip weapons. The seated
guard takes its arm rotations from the player's 0.70 clips. For great swords and
long blades the existing server two-handed bit selects 0.70 carrying sets 11
and 9 respectively. Both rigs have standing, walking, running, wound and guard
clips for these sets in both animation folders. Combat schools stay unchanged.

When a drawn pair changes to a two-handed weapon, the client retains the old
model until both arms have stowed their weapons. It then draws the replacement
from the back. A 1.5 s limit protects against missing arm clips. A new attack
skips the wait. Equipment and combat timing remain under server control.

### Reversing Z during the step and the pull

Client db339dcb reverses the unfinished portion of the paired pistol
step. Replaying a full step lifted the planted foot with the other
still in the air. In an early reversal on the newer male set, the
lower of the two toes reached 4.5 cm above its settled height.
The new solver checks 59 reversal points in both directions on each
of the four rigs, comparing both ankles with the outward path.

Clients 6d6c6fd5 and fa1f6e9e also run both arm clocks backwards
on a voluntary reversal and keep the palm offsets through the turn.
On the newer man's pistol and dirk return the left grip moved 24.5 cm
on the reversal tick at 30 Hz, down from 63 cm. When reversing late
in the draw, the right grip moved 3.0 cm at the belt handoff, down
from 44.9 cm with the earlier clock fix alone. Motion is still fast.
In one two-sword reversal the right grip travelled 41.2 cm in one
30 Hz frame as the arm opened back into guard.

The final 40 isolated takes covered both directions, four reversal
times and five combinations across both sexes and movement sets.
In all 78 frames per take the hands agreed on attachment and the
lower toe stayed within 5.5 mm above its settled height. Another
20 usual male takes with paired pistols or swords repeated the hit,
reversal and attack tests above. Both grips changed on frame 3 for
the third and sixth attacks. Both pistols fired on frame 43 as on
the single shots. No server timing, item data or original clips changed.

### Supporting hands on long blades and long guns

On two-weapons, client 3f8fc7f5 keeps the right fist and the sword socket
on the original 0.70 guard. Our left palm closes on the moving hilt late
in the draw and lets go early on return. The nine two-handed blade models
have 8.6 to 65 cm of geometry behind the main grip. We use the weapon
mesh without its glow. We keep 7.8 to 16 cm between fist centres, leaving
4 cm to the pommel where the handle allows. For the two shortest models
this means holding the end with part of the fist over it. The left collar
can come forward by up to 22 degrees if the elbow alone cannot reach.

Client 5fe11a7d measures the stock of each of the seven long guns at
2 cm intervals. The 0.70 left-hand mounting stays in place. Our right
palm follows the nearest part of the stock during the last part of the
draw and in the carrying poses. The correction does not drive attacks,
wounds or skills.

Offline estimates from the owner's original files, using the wrist
offsets recorded with the Deputy Captain and Agent's Doublet outfits,
cover standing, combat guard, walking and running on both rigs and both
movement sets. In the newer male guard the uncorrected second palm reached
23.8 cm behind the main fist. Silver Giant Sword ends at 20.3 cm.
The largest original palm distance from a gun stock centreline was
11.1 cm. An independent replay of the arm calculation put the palms
within 1 mm of the target in those source poses. These estimates omit
draw transitions and mesh intersections.

Client f6ccd33c separates the cutting edge's half-turn from the shoulder
path so a change of rotation direction cannot flip the Silver Long Blade
on return. In the usual male standing take the largest change of direction
between 30 Hz frames fell from 105.0 to 30.3 degrees. The tip displacement
fell from 218.8 to 92.1 cm. The Silver Giant Sword, Silver Long Blade and
High-Level Long-barrel Gun each had front and side draw and return takes
on the Deputy Captain outfit. All 12 takes reached the settled supporting
grip within 1 mm of the measured line. The gun still has a 7 cm gap
during the draw near the muzzle and needs a better handover. The two
additional item grants failed in this isolated inventory.

The client checks use another female outfit (3403001). With its actual
glove offsets the largest stock correction in running6 is 16.7 cm.
The checks now solve the elbow arc and verify remaining reach error below
1 mm and upper arm rotation below 50 degrees, in addition to the hand
movement limit of 32 cm. All 52,447 client checks passed. The local film
is Screenshots/TwoWeapons_LOCAL/review/back2_Back_LOCAL.mp4.

Client cc7e485f lifts a long gun muzzle up. Our right hand closes below
the muzzle and follows the barrel to the stock. Joint 24 selects the
shoulder path even when the 0.70 model needs no reflection, as with
Lost Fire Gun. Applying the same reflection rule in the offline checks
raised the largest running6 correction on outfit 3403001 to 20.5 cm.
All 52,515 client checks passed.

In front and side captures on the usual set, the male High-Level
Long-barrel Gun peak right palm distance to the barrel or stock axis
fell from 6.76 to 0.50 cm on the straight pull and from 13.8 to 0.91 cm
during transfer. The female Agent's Doublet takes with this gun and
Lost Fire Gun reached 0.37 cm during transfer. The largest distance
around the shoulder was 2.66 cm across both rigs. These are centreline
measurements. The right sleeve may still overlap the weapon at release.
The female inventory also allowed drawing and returning the High-Level
Giant Sword and Dragon Edge. All 20 back takes passed the grip checks.
The local film is Screenshots/TwoWeapons_LOCAL/review/bar2_Guns_LOCAL.mp4.

In eight newer female paired sword takes the hand changes coincided on
the chair, walking and running. Both seated ankle positions stayed fixed.
The minimum seated forearm separation was 6.9 cm and the left blade came
within 9.9 cm of the leg axis, previously 0.6 cm. These measurements
use bone segments and weapon axes, without cloth thickness.

### Paired blades on the usual female rig

Client 3a1104b8 adds a wrist turn in the interval between belt and guard.
The angle is ours. It fades out at both ends and uses the existing arm
clock. The two grip markers and the original 0.70 leg motion stay in place.
It applies on a chair or when a paired blade transition starts in a walk
or run on this rig. The chair also needs a different angle on return.

With the Agent's Doublet and two Glazed Swords at 30 Hz, the smallest
distance between blade axes rose from 1.4 to 10.3 cm in motion and from
2.2 to 10.5 cm on the chair. Seated left blade to leg axis clearance
was at least 8.4 cm after the change. All 52,519 client checks passed.
The newer male and usual female films are under Screenshots/TwoWeapons_LOCAL/review
as ven5_Chair_LOCAL.mp4 and ven7_Chair_LOCAL.mp4. On the man the hilt can
brush the trousers. Long points may enter scenery behind a chair.

The newer male and female sets also passed 12 and 16 front and side
back-weapon grip checks respectively. In paired sword to Broad Axe swaps,
the main wrist moved 4.4 cm on the newer man, 3.6 cm on the usual woman
and 4.0 cm on the newer woman at the model change. The newer woman's
sword axes were 4.8 cm apart at their closest before the switch.
No collision test here accounts for the complete blade or garment mesh.

### Mixed pairs in stride and on the chair

Client dc7180aa lets the two elbows pass each other for every paired
hip draw and return. A pistol uses the same opposite-side reach. On the
usual female rig the left pistol takes a separate path over the knee.
Client df2f8377 opens the empty arms in stride according to elbow position
and turns the main weapon up to 15 degrees away from the rising knee
after the pull. The usual female Glazed Sword with a left pistol came
within 0.6 cm of the leg axis in the running draw. After the change the
minimum was 11.8 cm in that take.

Client c100e853 continues our shoulder corrections into the short blend
from draw to guard and separates the two reaching arms before grip.
The keys are small rotations fitted in actor space against the recorded
axes. The player supplies the underlying 0.70 gait and guard. The hip
grip, straight slide and release times stay fixed. Starting a blow or
reacting to a hit cancels the extra arc.

At 30 fps we recorded both orders of Glazed Sword and pistol, two swords,
and two pistols on the four rig and movement set combinations. Each pair
had a draw and return on a chair, walking and running. Six additional
takes used the usual female dirk with a pistol. All 102 takes had exactly
one simultaneous hand change. The seated ankle positions stayed within
2 mm and moving takes kept their gait. Minimum distances in centimetres
across these samples, measured between centre lines, were as follows.

| Rig and set | Weapons | Forearms | Main to leg | Left to leg |
| --- | ---: | ---: | ---: | ---: |
| Man, usual | 9.2 | 8.9 | 7.9 | 7.8 |
| Man, newer | 9.7 | 8.1 | 9.6 | 7.1 |
| Woman, usual | 8.5 | 8.8 | 4.4 | 6.4 |
| Woman, newer | 8.0 | 7.5 | 8.7 | 8.5 |

A separate 60 fps walking pass recorded 24 takes of 120 frames each.
All four rig and set combinations used two swords and pistol with sword.
The third pair in each was falchion with sword (usual man), falchion
with pistol (newer man), pistol with falchion (newer woman) or sword
with pistol (usual woman). All changed hands together once and kept
walking. Minimum axis gaps were 8.0 cm between weapons, 8.8 cm between
forearms and 8.6 cm from either weapon to a leg. On the usual woman
the right sword came within 4.0 cm of the other forearm during the
two-sword return. The newer man's running sword return with left pistol
moved the grip 50 cm in one 30 fps frame. Check that turn separately.

These figures do not guarantee clearance between frames or account
for clothing, blade width or the guard. Empty sleeves may brush a grip.
The local comparison of both seated pistol and sword orders is
Screenshots/TwoWeapons_LOCAL/review/seatmix03_Pair_LOCAL.mp4 from df2f8377.
ClientChecks passed 52,561 checks at c100e853 including the arc endpoints
and bounds on the change of angle.

### Putting a pair away in stride

At 3c3b96cb the newer male walking and running guard gets 80 ms more
to lift a pair from the side. The main arm provides the same time step
to the other arm for the pose and fade. The 0.70 gait runs at normal
speed and the belt slide has its original duration. The added time
applies to this voluntary return only. An attack still cancels it.

In the 60 fps running take with a Glazed Sword and a left pistol, peak
grip travel in one frame fell from 23.6 to 17.0 cm. On the usual woman
the right sword passed 8.7 cm from the opposite forearm during the
walking two-sword return before release, up from 4.0 cm. At 405c1ffc
the repeat measured 8.8 cm and the corresponding right dirk with
a left sword measured 8.1 cm, up from 0.9 cm. The empty hand can still brush a stowed grip later in the run. The two examples
are side by side at normal and quarter speed in the local review film
Screenshots/TwoWeapons_LOCAL/review/return05_Pair_LOCAL.mp4.

At 120 fps a different start in the stride showed close passes missed
by the earlier walking samples. At 3c3b96cb the usual male running
two-sword return came within 2.45 cm. With a pistol in the right hand
and a sword on the left the closest sample was 1.77 cm. The newer
female running pistol and falchion came within 1.48 cm. Interpolating
grips and tips between frames suggested crossings in these takes.

Client 58367a73 fans the left blade away at the wrist early in the
return and adjusts the usual female shoulder arc with a short blade
on the right. Client 405c1ffc refines the usual female wrist turn for
the two different right-hand guards. These are our corrections over
the existing animation. They end before the straight slide.

The table covers 28 one-second 120 fps recordings, each pair walking
and running. Each take kept its gait and changed both attachments on
one frame. S, F, P and D stand for Glazed Sword, Glazed Falchion, Ship
Officer's Pistol and Rigger's Dirk, right hand first. The last three
columns give minimum axis gaps in cm. The estimate uses 20 linear
subdivisions per frame from just before Z through the handoff.

| Rig and set | Pairs | Weapons sampled | Weapons estimated | Forearms sampled |
| --- | --- | ---: | ---: | ---: |
| Man, usual | SS PS DS FS | 11.68 | 11.24 | 13.49 |
| Man, newer | PS PF SS | 9.69 | 8.83 | 18.78 |
| Woman, newer | PS PF SS | 10.62 | 10.43 | 14.24 |
| Woman, usual | DS DD SS PS | 12.03 | 11.69 | 10.84 |

The first three rows used 58367a73. The last used 405c1ffc, which
only changed the usual woman's correction. The shortest measured
weapon-to-opposite-forearm gap was 7.93 cm. The local player does
not sample an entire continuous sweep or the surface of an outfit.
These takes end shortly after release. ClientChecks passed 52,576
checks at 405c1ffc.

### Standing guard and seated short blades

The base standing, combat and chair poses come from 0.70. Client 7468a8f2
adds two steps for the wide paired pistol guard (see dual-wielding.md).
Client a76cd4f7 keeps the left weapon on the belt until contact and
adjusts shoulder, elbow and wrist paths for a standing pair and a
seated short blade. Client 503a6e7d opens the usual woman's left blade
earlier on return. The arm adjustments, steps and timing of both grips
are ours. Both hands draw together and put away together.

At 60 Hz the standing pass covered 128 takes across both sexes and
movement sets, followed by 40 side takes including dirk with falchion.
The chair pass covered 56 takes, seven short-blade combinations per rig.
Each 102-frame take showed both weapons and a single simultaneous grip
change at frame 25 on draw or 52 on return, counting from zero with
Z at frame 12. Seated ankle displacement stayed below 2 mm. The first
standing camera was inside a wall. We repeated the tests in the open.

The usual man's standing dirk and sword draw went from 0.56 to 10.4 cm
between weapon axes at the closest sampled frame. For the usual woman's
standing two-sword return we also subdivided each frame interval into
ten equal steps, linearly interpolating the weapon endpoints. Estimated
clearance rose from 2.0 to 12.7 cm at 60 Hz and 3.6 to 14.7 cm at 120 Hz.
The latter pass covered five pairs, ten takes at 192 frames each.

The smallest seated separations at 60 Hz were 7.56 cm between weapons,
6.93 cm between forearms and 5.23 cm from weapon to leg. The usual
woman's returning sword passed 3.61 cm from the opposite forearm with
a dirk on the left. A resting hand can come within 2 cm of a stowed
weapon. The main dirk socket trace can read 4.6 cm from the grip.
These are segment and socket measurements. Cloth, blade width and
nearby furniture can still overlap, particularly beside the railing.

52,600 ClientChecks passed. Local review films under
Screenshots/TwoWeapons_LOCAL/review are still01_Pair_LOCAL.mp4
(standing and seated, usual man) and feet01_Pair_LOCAL.mp4 (steps
with pistol and dirk, both newer sets). Both include quarter speed.

### Solo weapons in stride

Clients a747b128 and 48df1c87 add shoulder angles for the free arm,
an eased approach to wide hip reaches and a 16 degree tilt around the
gun grip as the stock passes the thigh. These are our adjustments.
The player's 0.70 walk and run continue underneath. The tilt is zero
on the straight pull and at the final grip. The existing slower return
for the newer man's paired guard also serves his solo hip return.
Both female solo hip movements use the same extra 80 ms. Combat can
still take the weapon immediately.

The isolated player recorded 112 baseline takes of 72 frames at 30 Hz.
Each rig and movement set walked and ran through the draw and return
of a sword, falchion, pistol, Broad Axe, great sword, long blade and
long gun. Each take changed attachment once. The walks covered at
least 3.7 m and the runs over 9 m. The axe and both large blades
settled on the supporting grip. The retest covered all 64 affected
takes, then repeated the newer man's 12 solo hip takes after the
final adjustment. The newer man's running sword return peaked at
24.2 cm of wrist travel per frame, down from 36.3 cm. The running
pistol return is still fast at 29.5 cm per frame.

On the usual man's running falchion return, forearm centre lines
passed 19.6 cm apart, up from 0.7 cm. On the newer man the falchion
axis stayed at least 8.7 cm from the opposite forearm across the
four final takes. Across the four rigs, the closest sampled vertex
of the High-Level Long-barrel Gun was 9.9 cm from a thigh axis.
These samples exclude clothing and other starting phases. A sleeve
can brush a hilt. The usual woman's sword came within 7 cm of a leg
axis on the running return. See the usual man's falchion and newer
man's gun at normal and quarter speed in the local client film
Screenshots/TwoWeapons_LOCAL/review/strideclip01_Pair_LOCAL.mp4.

### Seated solo draws and returns

On the usual man, lowering the Broad Axe into the 0.70 guard placed
the shaft across the thigh during the draw. The single pistol barrel
intersected the leg axis at rest. The newer man's forearms crossed
during the reach. Client 9679f886 lifts the arms around the line
through the shoulders. Client d73e50ac adjusts the lift for each rig
and weapon class. On a single hip draw the empty arm moves aside.
On a back draw both arms and the holder turn together. Our lift
follows the turn after the straight pull. The seated axe grip now
uses the seated overlay's weight so sitting0 cannot cancel the
supporting hand adjustment on every frame. Paired paths are separate.

The final 56 chair takes cover both sexes and both movement sets with
sword, falchion, pistol, Broad Axe, giant sword, long blade and long
gun, drawing and returning. Each take was 102 frames at 60 Hz with
Z on frame 12. All had one attachment change, on frame 25 at the
hip or 30 from the back and 52 on return. Both ankle positions
stayed within 2 mm. One newer male axe capture used a second chair
because a town character occupied the first.

The opt-in trace now measures the right palm against the fitted axe
shaft. The visible handle can be several centimetres off the model
axis. The settled support grip was within 1 mm on the shaft, the
two blade hilts and the sampled long gun stock. In the usual man's
axe draw the closest shaft axis to leg distance rose from under
1 mm to 22.7 cm above the grip and 17.4 cm below it. The newer man's
forearm separation rose from 0.2 cm to at least 28.8 cm on his
single sword and falchion draws and returns.

Limits include a 4.9 cm stock-axis to leg pass during the usual
woman's return and 4.7 cm between forearms on the newer woman's
long blade draw. These measurements do not account for mesh width,
sleeves, the chair or nearby walls. See the usual sets side by side
in Screenshots/TwoWeapons_LOCAL/review/chair01_Pair_LOCAL.mp4.

### Single weapons and swimming interruptions

With client 3a1104b8 in the isolated player, 48 standing takes covered
Glazed Sword, Glazed Falchion and Ship Officer's Pistol, both rigs and
movement sets, front and side views, draw and return. Each 72-frame take
had one main weapon throughout, no secondary weapon and exactly one
attachment change in the requested direction.

In eight forced swimming0 interruptions on the usual rigs, both paired
swords or both pistols left the hands on the first swim frame. Returning
to standing restored the requested Z state in both directions. The test
forced the animation, without entering water. The owner's 0.70 mainman
and mainwoman files list swimming0, swimming9 and swimming11 on the usual
set, no swimming clips on the newer set and no jump clips on either set.
The interruption rules cover those names, but there is no corresponding
jump or newer swimming motion here to validate in the player.

### Pair to Broad Axe and moving draws

In two isolated 30 fps takes on 12abc8ba the inventory change released both
swords together, then started the back draw ten frames later. The switch
replaced the old skeleton while the hands were still lowering. The wrist
positions changed by 41.8 and 47.4 cm in a single frame. Client 9462dc1d
waits until both arm weights reach zero and continues the same unarmed loop,
including its step events. Attack priority and the 1.5 s fallback still apply.

The original 0.70 walk and run clips for sets 0, 1, 2, 4, 5, 6, 9 and 11
are present for both captains in both movement sets. Their lengths can differ.
For instance the usual man's running0 spans 12 intervals and running11 spans
10. Our transition in 74f3dfaa compares the vector between the ankles at
32 points around each cycle. It uses the best relative phase when equipment
changes mid-stride. The new checks compare 128 change points with restarting
at frame zero. Across 56 combinations of rig, movement set, gait
and school, the mean of the per-clip RMS ankle-vector errors fell from
88.0 cm to 5.2 cm. The largest remaining RMS error is 34.7 cm in the
usual female run for sets 9 and 11. This compares the two source poses
before blending. It does not measure foot sliding against the ground.

In two repeats with client 66ac1e16, both swords released together and
the back draw began 17 frames later. The wrists moved 7.8 and 0.1 cm
on the switch. The following reach still peaked at 30.2 cm in one frame.
Both walking sequences changed stance without restarting the cycle.
The first attempts at running played walking clips and were excluded.

In the usual male chair test, both ankles stayed fixed over four 72-frame
takes and both swords changed attachment on frame 14 drawing and 27
returning. The forearm centre lines came within 0.6 cm and the left blade
within 1.3 cm of the leg. The tavern counter and wall blocked the cameras.
This needs another pass for clearance and a better camera.

Client e7ab2bb1 applies the shaft correction to the man's axes as well.
The elbow uses the forearm hinge axis to keep its bend near full extension.
The usual male attack1_4 with model 4001310 peaked at 71 degrees per source
frame in the first correction, then 50 degrees with the hinge adjustment
(29 in the original). Across 36 standing, walking and running tests with
three axe models, both rigs and both movement sets, the largest measured
palm gap to the shaft fell from 9.4 cm to under 0.1 cm. These are isolated
clip measurements. ClientChecks passed 48,090 checks.

For the next eight takes, the isolated captain received extra carrying
capacity with the local GM command, so the inventory no longer forced a
walk. The usual male rig covered 3.77 m walking and 9.43 to 9.44 m running
in each 72-frame take. Both swords attached on frame 16 or released on 29.
The Broad Axe attached on 19 or released on 29. Each trace showed one
change of weapon set and kept the gait throughout. Across the four axe
takes the supporting palm was 1.4 mm from the reconstructed GM shaft in
the first ten frames before putting away and the last 22 after drawing.
The model's Z axis alone would give a misleading 9 to 10 cm here.
The sword forearms still pass close together, as little as 0.8 cm between
their centre lines while walking. Fixing this must preserve simultaneous
grip and release. These captures are diagnostic only.

### Crossing the arms and changing to a Broad Axe

Client 799c9d4e adds our elbow swivel about each shoulder-to-grip line,
raises the empty right hand, opens the seated left guard and blends the
reach to the back over 0.24 s. The player supplies the 0.70 gait and guard.
With the usual male rig, the forearm centre lines stayed at least 9.8 cm
apart while walking and running with two Glazed Swords. The seated minimum
was 4.3 cm. The left blade came within 6.1 cm of a seated leg. Centre lines
do not include blade width, clothing or skin. The tips still pass close.

In the filmed change from two drawn swords, the hands released both on
frame 41. On frame 58 the equipment changed and the right arm began to
reach for the axe. Wrist displacement across that change was 3.1 cm
on the right and 0.1 cm on the left. The inventory change replaces the
two stowed models together. The axe then comes off the back.

The usual female rig still brought the forearms within 1.8 cm after
release. On the newer male set, both stowed weapons disappeared on a chair
when sitting0 played without an overlay. Client 4373142b uses the actual
chair flag for both hands and raises the empty wrist near the opposite
elbow. ClientChecks passed 48,094 checks. Repeat both original cases.

On the newer female set in Venice, four 72-frame chair takes kept both
ankles fixed and both weapons visible. Both grips changed together on
frame 14 drawing and 27 returning. Walking and running kept their gait
and changed grips on 16 and 29. The seated left blade still crosses a
thigh (0.6 cm between axes on frame 29). The right reach also reported
up to 7.3 cm of residual gap during the pull. These need further work.

Client a6cc341f adds a seated left wrist turn. We fitted the turn to each
rig and movement set using the recorded shoulder, wrist, thigh and blade
positions. The second holder rotates about the wrist during handover. On
the newer female rig the right hand travels 11 cm along the blade while
seated, down from 20 cm. The time allowed for this stays the same.

Replaying the captured poses numerically with three interpolated samples
between frames predicts 9.6 cm of left blade clearance to the leg during
the newer female turn out and 11.2 cm on the way back. This only models
the wrist turn. The newer male return still predicts 4.2 cm. Neither the
numbers nor the shorter pull have been confirmed in a player retake.
The local runtime compiled at b52ce881. All 48,122 ClientChecks passed,
including unchanged grip times at 30, 60 and 120 Hz and the seated
wrist turn returning to zero at the grip and both ends of each clip.

## Draw sample for the following update (two-weapons branch only)

The two swords use opposite hips. The broad axe hangs over the right shoulder.
These locations still use the existing outfit and model adjustments. The 0.70
stance and weapon mounts supply the final grip. The reach clips, extra pull along
the blade or shaft and handoff are ours. The first sample uses the following
estimates, subject to film review.

- Run the arm clips at 75% speed. Hold the grip pose for 0.267 s while drawing the
  sword 20 cm along its axis or lifting the axe 16 cm out of the back strap.
  Put-away follows the reverse path at the release event.
- [owner] Both hands draw together and put away together. A little clipping at
  the crossing is acceptable. The common offhand code no longer waits for the
  right hand in either direction. The paired swords share the same source
  markers at 30 Hz, with grip on frame 5 and release on frame 9.
  The right elbow lifts over the left during the crossing. An attack can
  interrupt the draw.
- The right palm leads the axe around the shoulder. The left palm meets the shaft
  as it turns into the two-handed stance. The lower body keeps its current clip.
- On return, turn the second sword point outward by up to 12 degrees during
  the turn. At the start of the straight slide this adjustment is zero.

In the initial staggered film sample (man, usual set, two Glazed Swords, broad axe), the
minimum distances between the sword axes at 30 Hz across the three outfits
were 5.7 cm on draw and return, 9.1 cm in the alternating attacks. The closest
forearm centre lines on return were 28.2 cm apart. The lowest sword point
was 6.4 cm above the figure's ground plane. These measurements approximate
clearance. The measured palm target error at the right hip draw grip reached
4.2 cm in tight trousers. Films and traces stay local.

The simultaneous revision at a0e5558c was filmed in the same three outfits
from four angles. At 30 Hz the two hilts travelled along the blade axes on
the same frames. The largest difference in travel per frame during that
slide was 1.2 mm drawing and 0.5 mm returning. Forearms overlap briefly.
The minimum blade-axis distance was 0.7 cm drawing and 5.7 cm returning.
This check covers the paired swords only.

The mixed blade films at efebbc24 and 3a1437bf use the same timing.
We filmed sword with falchion in tight trousers, falchion with sword in
the long coat and two falchions in the green vest (man, usual set).
Across four views per pair, the two hilts slid together in all 12 draws
and 12 returns. Maximum travel difference per frame was 0.9 mm drawing
and 0.5 mm returning. Minimum blade-axis distances were 1.7 cm drawing,
9.4 cm attacking and 9.4 cm returning. Brief forearm and broad blade
overlap remains during the crossing. These were standing tests.

### Belt travel with the existing off-hand items

At 9a935d63 the two hip tracks pause together for the straight slide.
A pistol travels 12 cm along its barrel and a short blade 20 cm along
its blade, both estimates. The hand reaches for the opposite hip.
The hip marker tests include the pistol variants on both hands. An
attack can take the off-hand weapon immediately during either stroke.

Local films use the Glazed Sword with the Ship Officer's Pistol or
Rigger's Dirk and the Glazed Falchion with the same pistol or Boat Hanger.
The test captain equips these through the existing off-hand slot.
The standing draw can still briefly overlap the sleeves at the crossing.
The common travel selector also enables the back stroke for greatswords
and long guns. See the later results under Supporting hands on long blades and long guns.

### Pistol drawn with a left blade

At f504329f we filmed the usual man with a Ship Officer's Pistol
and the Glazed Sword, Glazed Falchion, Rigger's Dirk or Boat Hanger.
The local bridge supplied the second model. Both hands take and return
the weapons together with the existing hip placements. In eight views
at 30 Hz, peak travel along the barrel and blade was within one frame
on both strokes. The closest grip-to-tip segments measured 7.2 cm
on the draw and 16.0 cm on return. Including the handles the minimum
was 2.9 cm. The crossed forearms still overlap briefly. These are
standing trials, with no cloth collision simulation.

### Two copies of the Ship Officer's Pistol

At 08e2f27c the usual man drew and returned both pistols together
in the Deputy Captain uniform and Quanzhou robe. The four recorded
views put the grips 18.7 to 20.4 cm to either side, within 4.1 cm
of the center in depth. Both pulls peaked within one 30 Hz frame.
The grip-to-muzzle segments stayed at least 11.0 cm apart on the draw,
10.5 cm on return and 34.3 cm during the alternating shots.
The forearms can overlap at the crossing. The closest pistol segment
passed 3.7 cm from a leg bone on the draw, so a sleeve or wide coat
can still clip. These measurements cover the standing preview.

### Short blades on the opposite hip

At 2a67caa5 the development preview passes the visible primary model
to wear_model_push, including when a short blade replaces an equipped
sword or falchion. Both hip strokes use the previously approved common
grip and release markers. The short blade's length is taken from the
mesh in the clearance checks. The six measured reaches in OVR811 to
816 order are 36.2, 54.5, 39.2, 60.3, 48.0 and 47.2 cm. These are
our item models. The character's underlying movements come from 0.70.

The sb2 recordings cover all six primary short blades in twelve
standing draws and twelve returns. The long coat, green vest and
trousers each appear with two pairs. The hand paths overlap briefly
at the belt, particularly for the dagger and pistol. In the dirk and
sword draw the centre lines came within 1.7 cm. In the hanger draw
a passing guard hid the side camera, so the review shows a closer
view of the front take in that panel. The separate side recording
of the alternating blows remains visible.

## Places [owner, coordinator]

| What | Where when put away | Values |
|---|---|---|
| One-handed weapon of the right hand, a single pistol too | left hip | `wear.*.json` |
| Weapon of the left hand (pistol, off-hand blade) | right hip | `wear_left.*.json` |
| Two-handed: great swords, two-handed axes, long guns, fishing rod, pickaxe, hoe, hammer | back, slanting, grip above the right shoulder, long guns muzzle up | `wear.*.json`; without the files a weapon stays in the hand |

- **Pistols hang at the side of the body, not at the front of the belt [owner, 2026-12-27]**: at the hip opposite the hand that wields them, like the blades. The
  left-hand pistol's place is `Lpistol` in `wear_left.*.json`. On a chair a pistol lies as `sit` in `wear_sidepistol_push_pose.json`, everything else as standing.
  The present draw and put-away clips miss these places by 14 to 32 cm [measured by the 3D session]; new ones are ordered and take the old ones' names in
  `offhand_pistol.*.json` and `offhand_blade.*.json`, so no new build is needed. The right hand has its own at the left hip: `wear_draw_hip.*.json`, bones 16 to 20,
  clips `draw` and `put_away`, for pistols `draw_pistol` and `put_away_pistol` when they are there; without the file the left hand's are mirrored. A weapon changes hands at the clip's event (`grip`, `release`), never at a fixed frame. `reachGrip` is the grip in the hand
  bone's space: around that event the client bends the elbow (3 to 140 degrees) and turns the upper arm until the hand is at the grip (`ArmReach`), out of reach it leaves a gap. `turn` in
  `wear_draw_back.*.json` is the way of an axe, polearm or gun from the back into both hands (`ShoulderWay`); the stance of the body changes at the event. A blow breaks all this off at once.
- **One-handed axes** (action set 8, 46 articles) hang at the hip like the blades: the right hand's at the left, the left hand's at the right, head down like a sabre
  [design: carried upright a long shaft would hit the arm]. The client leans each one by its measured length and head so that it keeps off the leg and the ground (`HandAxe`).
- **Axes with a new seat** take their places from `wear_newaxes.*`; `wear_newaxes_models.json` names the models (4900003, 007, 016, 017, 020, 047, 051, 054, 060, 062). An older axe joins the list
  on the day its own file is replaced, not before.
- 0.70's clips hold axes and long guns by the left-hand socket [fact: `ActorFactory.OffHandSet`]. They go to the back whatever socket they use.
- **The Control Panel's newer movements** (`animation_new`) may have values of their own: `.new` before `.json` in any of these names
  (`wear.man.new.json`, `wear_push_pose.new.json`, `wear_draw_hip.woman.new.json`, `offhand_blade.man.new.json`). Without such a file that set takes the common one. The places
  were measured on the older set only; the newer one follows. Such a file stands for the common one as a whole, nothing is merged. Changing the set in the Control Panel makes every figure anew
  within about half a second, with the values of the chosen set (not seen in the game yet).
- **A single model that is thicker than its kind** or lies otherwise has its own addition in `wear_model_push.json`: `{"4900061": {"push": metres, "pitch": degrees}}`, or one such pair for each
  posture (`stand`, `battle`, `walk`, `run`, `sit`). It is added to the outfit's values, along the same axes. Without file, model or number nothing changes. The client limits neither number.
- Hips hang on bone 3 as today, the back on the chest (bone 14). Each place gives way to the cloth by outfit and posture with push and pitch, as at the belt.
  On the back a hat or long hair counts too.
- Only the off-hand blades have a sheath. Everything else hangs bare for now [coordinator].

## State and message [proposal]

- The server keeps the state; the client asks with the command `WeaponsAway 1` or `WeaponsAway 0`, as Swift Stride does, and shows it at once without
  waiting. The server's answer is the last word.
- One new number property at the end of `properties.json`, visible to others, sent only when it changes: **`WeaponsAway`**, the sum of 1 (put away) and
  2 (the main weapon needs both hands). The 2 is needed because another player's look tells the model of his weapon, not whether it is two-handed.
- **`ActionSet` stays the weapon's.** Cursor, gathering and the bots read it [fact]. The client plays the clips of set 0 while the weapons are away.
- Saved with the character [coordinator]. A new captain starts with the weapons put away. A save from before has no entry and keeps them in hand.
- The original 0.70 client does not know the property and shows the weapons in hand, as today.

## What draws, what puts away

| Event | Effect |
|---|---|
| Z, not while typing | the other state |
| own attack, shot or combat skill, on land | drawn; the blow is neither later nor weaker |
| start of a duel, an arena round, a boarding | drawn |
| being hit | nothing by itself [coordinator]: he draws when he strikes back |
| gathering with a tool | in hand for the work; about 4 seconds after the last piece back to the state chosen before [coordinator]. Work never changes the saved state; a fight in between does |
| end of a fight | nothing: they stay in hand until Z. This replaces the off hand's own putting away after 8 seconds |
| another weapon put on | the state stays; the new weapon appears where the state wants it |
| sitting, gestures, talking, smoking, swimming, at sea | out of sight for that time as today, afterwards the state from before |
| death, prison, change of scene, login | the state stays |

**Bots** follow a rule of the server and need no message of their own: in a settled place they put the weapons away while they loiter, sit or trade; outside they
carry them in hand; they draw to fight. **Guards** and other NPCs hold their arms as today.

## Movement

- **Clips [fact]:** both player bodies have the peaceful `standing0`, `walking0` and `running0`, and the talking and sitting ones. Nothing is missing.
- **Hips:** our own draw and put-away clips of the left arm exist. The right arm gets the same clips mirrored, as the pistol's arm is already mirrored from 0.70.
- **Back:** a movement of its own for the right arm, over the shoulder, about 0.5 s. Ordered from the 3D session: `draw` and `put_away`, man and woman, with
  the frames in which the weapon changes hands. The client reads them from
  `wear_draw_back.*.json` (bones 16 to 20, clips `draw` and `put_away`, otherwise the form of `offhand_blade.*.json`). Until that file is there the weapon changes
  place without the arm.
- **Legs go on** walking and running. With a pair the right hand starts and the left follows 4 frames later (0.13 s), or the forearms press into each other before the chest; both
  together take 0.63 s. A blow waits for neither.
- **When a blow comes first:** the blow's clip starts at once and the weapon goes to the fist in the first tenth of a second, so it is there before it strikes.
- **Sound:** 0.70's list has none for drawing or putting away, only those of putting an article on: sword SE3013, falchion SE3026, axe and polearm SE3025, gun and pistol SE3015 [fact]. Using
  them for drawing is ours [coordinator]: at half loudness, when Z or an attack draws. Other captains are heard drawing from near by (estimate): full to 3 m, a quarter at 12 m, nothing from 20 m on, and at most one every 0.4 seconds, so a crowd makes no rattle. One sound for a pair, none for putting away, none for a tool.

- **To check after the merge with the articles:** the axe 4900047 (places of its own), a character pack, and a very thick coat (Storm-Coast) with weapons on the back.
- **Sitting on the ground** nothing put away is shown, neither at the hip nor on the back: it would go into the ground. A long weapon goes shortly before he is down
  and comes back when he is nearly up (`GroundSeat`, 2026-12-29). On chairs and benches both stay.
- **Known and left so:** on a seat with a back the lower end of a two-handed weapon goes through it [coordinator].
- **Known and left so:** at the hip the edge of a single-edged blade points up and back, as a katana is worn; a European sabre would hang edge down and forward. The place files
  turn first and second blades alike (seen in the game on the second only). Turned round, the blade would probably spin about half a turn in the hand while drawing [estimate, not tried; coordinator 2026-12-27].

## Key and texts

- Z alone is free; Ctrl+Z stays the ship window [fact].
- The key is fixed, like all others [coordinator]. Changeable keys would be a job of their own.
- Texts: the help window, the list of keys in the guide "Getting started", a line in "Land combat". English first, then the other five languages.

## Must not break

- **Character packs** (`PackAvatar`, the owner's local game): the weapon is moved by its own holder bone, not by the pack's wrist, as for the off hand. Checked with a pack on.
- Fading out, death, the picture of the character in his window (shows the weapons in hand, so that one sees what he wears [proposal]), the camera shake of a blow.

## Tests

Server: a second client sees the change; attack, skill, shot and duel start draw; a boarding draws; relog and change of scene keep the state; an old save has them in hand, a new
captain put away; the tool goes back after the work, but not after a fight in between; a bot in a town and in a fight; no message without a change. Client: `ClientChecks` for places and the reading of the files.

Pictures: man and woman, coat and dress; one-handed, pair, two-handed, long gun; front, side and back; standing, walking and running; drawing and putting away as film.

## Guide lines held back

Until wear.man.json, wear.woman.json and the draw clips are delivered the client's Z key does nothing, so the player guides
do not mention it: the section "Putting your weapons away" in guides/land-combat.md and the Z row of the key table in
guides/getting-started.md were taken out (their translations stay in data/i18n/*/guides.json). Put them back with the delivery
(git show of the commit "small-next: hold back the Z guide lines").
