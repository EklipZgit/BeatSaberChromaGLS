# Beat Saber 1.44.1 live ferrofluid tests

From the BeatSaberChromaGLS root, close Beat Saber and run:

```powershell
pwsh ./RunLiveGameTests.ps1
```

The runner builds Release-1.44.1, loads it alongside a separate BSIPA test DLL, and starts the actual game in FPFC. It verifies that the game reports 1.44.1, waits for the enabled menu ferrofluid cube to spawn, and drives the game's own rigidbody, grab joint, floor, and enclosure wall. Enable ChromaGLS, the ferrofluid cube, and the ferrofluid sphere in the selected install beforehand. The game exits after the checks or at the runner's timeout. When finished, the runner unconditionally removes `ChromaGLS.LiveTests.*` from both `Plugins` and `IPA/Pending/Plugins`, and restores the original ChromaGLS DLL by hash. It leaves the selected native player in place.

`-UseInstalledPlugin` checks the exact installed DLL, including a Debug/tweaks build. `-BuildOnly` compiles without opening the game. `-GameDirectory` overrides `BEATSABER_1_44_1`. This suite is separate from `RunAllTests.ps1` and the Editor tests.

For interactive replays, install the companion while Beat Saber is closed:

```powershell
pwsh ./RunLiveGameTests.ps1 -InstallMenu -UseInstalledPlugin
```

Start Beat Saber and open **Ferrofluid scenarios** in the main mod menu. Choose a scenario to close the panel and run it on the live menu cube. Each button uses the same setup as the automated suite. Enable the ferrofluid cube first. Remove `ChromaGLS.LiveTests.dll` from the game's `Plugins` folder while the game is closed to remove the menu. A subsequent automated run temporarily installs the companion and unconditionally removes `ChromaGLS.LiveTests.*` from both `Plugins` and `IPA/Pending/Plugins` when finished.

The held lateral sweeps use the production joint and stick torque, then let the native scene advance between measurements. The tilted drops seed 3° and 9° release poses with zero horizontal speed. The wall setup supplies inward acceleration and offsets gravity so a downward fall cannot count as rolling in the direction of the slide. The companion temporarily isolates the test cube, production floor, and production wall from the other toys, menu props, and FPFC head. It records physics state at fixed ticks and real collision points close to the surface.

| Scenario | What the assertion checks |
|---|---|
| Centered corner grab and drop at 15 RPS | The corner stays close to its starting point, the cube stays aligned, and spin survives the landing. |
| Grab 1 cm off the corner | The hanging cube develops an off-diagonal spin in air. Floor contact reduces the alignment error and late tip excursion while spin continues. |
| 3° and 9° tilted releases at 20 RPS | Each heading sweeps coherently at a plausible fraction of the fast-top prediction. Each ground tip travels centimeters in both windows and changes direction. |
| Held 15 RPS lateral sweeps | The actual grab joint follows slow and fast side-to-side motion. It stays airborne and the axis stays within the reference's deflection, turn-rate, and total travel limits. |
| Grab reposition | The physical and visible grab points close a rising fraction of the gap from 10 cm to 1 m. Large right-angle jumps reach the target immediately while the spinning body retains both velocities. |
| Fast throw | The grab follows an accelerated 8 m/s sweep. A virtual controller then moves and drops its trigger in a single frame. The game must apply the held position update and launch at the measured frame-to-frame velocity. |
| Grip recovery | Both release orders and a fast spinning acquisition return the grabbed point to the cursor over about a quarter second. Dropping one hand keeps the cube's immediate motion. |
| Held sweep contact | A held cube crosses a free sphere between physics samples and sweeps into a sphere on the floor. The sphere receives the sweep speed and the cube's surface receives a backward impulse. |
| Plain fluid ripples | Real floor and wall impacts excite waves on both smooth fluid toys, and steady spin drives a moving wake. The fluid path carries no particle height map. |
| Flat slide at 6 m/s | On the floor and on the loaded wall, the cube develops roll speed and tips past 45° before hitting the other support. These are gameplay expectations for the current materials. |
| Corner grip setting | The production contact-configuration path receives two slider values, and both effective corner friction and horizontal response are measured. BSML interaction requires a separate UI check. |

For a fast top, `mgℓ/(Iω)` gives a useful order-of-magnitude estimate for precession. The contact normal turns the angular momentum, and sliding friction can shrink an off-axis wobble or change the incline. A true corner pivot can remain in place while the center of mass precesses around it. The live suite checks recovery and traveling drift as desired behaviors for this cube, with a tolerance for elapsed time. [OpenStax on fast-top precession](https://openstax.org/books/university-physics-volume-1/pages/11-4-precession-of-a-gyroscope) · [Rutstam on gliding top contact](https://arxiv.org/abs/1204.1123)

For held motion, the reference integrates a rigid cube on an ideal pivot following the same hand command. In the pivot's translating frame, `dH/dt = m r × (g − a_hand)` with `r` from pivot to center of mass. The measured COM moment `I` gives the moment along the corner axis. The perpendicular moment at the pivot is `I + m|r|²`. The reference integrates angular momentum and the lever together, starting from the live spin and lever, and checks convergence at 1 ms and 0.5 ms. The live axis is sampled at each physics substep. Its maximum turn rate reveals rapid wobble, while total axis travel counts repeated motion that could cancel out in an endpoint comparison. The test allows 25% engineering headroom above the ideal reference for differences between the prescribed pivot and the real compliant joint. This is a regression tolerance. The physical prediction comes from the measured mass, inertia, lever, spin, and command. [Cambridge rigid-body and top dynamics](https://davidtong.org/teaching/classical-dynamics/dynhtml/S3)

Dry-friction slide speed alone does not create an overturning threshold. For a flat cube under simple Coulomb sliding, the friction torque is approximately `μNh`, while the normal contact can oppose it by shifting up to half a face width from center. For this geometry, friction, load, and how the edge catches determine whether sliding turns into a roll. The current 6 m/s floor and wall expectations describe the intended game behavior. [Purdue on sliding versus tipping](https://www.purdue.edu/freeform/statics/wp-content/uploads/sites/13/2019/10/Lecture_19_Filled.pdf)

Each run writes to workspace `Scratch/ferrofluid-live/<UTC>/` or the new directory passed as `-OutputDirectory`. `result.tsv` records every pass or failure and its measurements. `physics.csv` contains seeded poses, body samples, collision IDs, points, normals, and separations. `sweep-axis.csv` records angular velocity at each held-sweep substep with its elapsed time and duration. `runtime.txt` identifies the game version, Unity player type, plugin hash and MVID, and native collider IDs. `player.log` covers that launch. A missing result, harness error, or failed assertion returns a failing PowerShell command.

`-MenuSmoke` opens the actual mod-menu panel and invokes its bound 9° button in the player. A successful menu invocation writes `menu-smoke.txt`. The two physics assertions for that replay still determine the exit code.
