# Current release — native 0.5.14 / Companion 0.3.10

The feature-complete playable port includes the native execution backend, full story guide and Current advice, configurable controls, reward/travel options, enhanced original pixels and guarded widescreen scenery/actors. This update fixes battle-effect widescreen, screen-shake seams and battle-menu slide speed. Achievements now come from the official RetroAchievements set in Casual mode ([how it works](docs/RETROACHIEVEMENTS.md)). [Release notes and known limits](docs/RELEASE-0.5.14.md); [0.5.14.4 performance and RecompLauncher update](docs/RELEASE-0.5.14.4.md); [0.5.14.5 RetroAchievements](docs/RELEASE-0.5.14.5.md); [0.5.14.6 speedups](docs/RELEASE-0.5.14.6.md).

Native execution is enabled by default with automatic guarded interpreter fallback in normal operation. Developer checks do not certify every campaign path as 100% native/AOT. Unsupported background resources retain guarded original-view fallback; players verify campaign/story accuracy and report reproducible problems.

Further work is driven by concrete player bugs and newly observed failures. Existing qualified cases and the enemy sweep stay closed unless an affected change warrants a focused check. HD replacement art, MSU work and CPU experiments remain deferred.

## Planned platforms

Linux and Android development builds have started. [Build preparation and limits](docs/PLATFORMS.md). Android includes original touch-control source following the familiar SNES layout, ROM import and a persistent overlay hide/show option for controllers. Neither platform has a released or gameplay-qualified binary yet.

---

## Historical implementation notes

The dated notes below describe earlier versions and their then-open work. They are not a current task queue or instructions to repeat completed checks.

# Roadmap

The [native 0.5.6 WIP update](docs/NATIVE-PROGRESS-0.5.6.md) advances original game execution through native update 105 / source 134. The complete late-game laboratory event now runs without the 103 fallback calls found in its preceding build, with exact state, clocks and audio preserved. Separate staged checks cover four growing-town layouts and original builder recruitment without fallback. Full native/AOT conversion remains unfinished; players provide campaign feedback.

The target is a polished, editable Windows PC edition with attractive original
pixels, true wider scenery/actors, reliable controls/audio and a useful journal.
The port recompiles original instructions through the pinned whole-program
analyzer/emitter and retains original execution where it cannot yet prove a
supported path. Reviewed entry metadata and proved prefixes now broaden that
automatic generation through normal Setup. Complete native/AOT execution
remains unfinished; authored presentation and guidance features
have their own bounded coverage.

The [native0.5.1 continuation/effect bundle](docs/FOUNDATION-NATIVE-TRAVEL-CONTINUATIONS-2026-10-12.md) adds source-certified stack/return/addressing and selected-task/redirect continuations, authenticated active82 variable effects and dormant observer performance repair. Exact finite execution, visible rendering, keyboard/indexed-pad, paced audio, installation and source-profile checks remain separate. Complete native/AOT and remaining rendering/native work are unfinished.

The [native 0.5.0 callback/travel update](docs/FOUNDATION-NATIVE-HOOK-TRAVEL-OFFSETS-2026-10-12.md) advances original-callback native instruction execution and source-derived active travel offsets. Full native/AOT and remaining scene/effect rendering are unfinished.

The [native 0.4.9 descriptor instruction update](docs/FOUNDATION-NATIVE-DESCRIPTOR-REGIONS-2026-10-12.md) advances source-certified generated instruction execution inside original scheduling. Full native/AOT conversion remains unfinished.

The [native 0.4.8 native-region/parked-offset update](docs/FOUNDATION-NATIVE-REGIONS-PARKED-OFFSETS-2026-10-12.md) converts original scheduler-owned poll instructions and extends exact parked sprite offset rendering. Full native/AOT conversion remains unfinished.

The [native 0.4.7 Current/native-bit update](docs/FOUNDATION-CURRENT-JOURNAL-NATIVE-BITS-2026-10-12.md) supplies dedicated automatic advice for all original chapters while preserving finer current-state leads and the full Guide. Exact TSB/TRB memory-bit execution expands faithful native coverage; full native/AOT remains open.

The [native 0.4.5 sprite-offset update](docs/FOUNDATION-SPRITE-OFFSETS-WIDESCREEN-2026-10-12.md) adds packet-owned nonzero0471/0473 transforms for compatible ordinary actors/effects. Original terrain, packet, raster and center guards remain; large/travel offsets and ambiguous layouts retain fallback.

The [native 0.4.4 effect rendering update](docs/FOUNDATION-VARIABLE-EFFECT-WIDESCREEN-2026-10-12.md) adds a bounded original variable-effect path in the widescreen margins. Original descriptors resolve the pieces; completed packet and displayed-resource checks own the added pixels. Unsupported anchors, offsets and layouts retain fallback.

The [native 0.4.3 presentation bundle](docs/FOUNDATION-GUIDE-TRACKING-WIDESCREEN-2026-10-12.md) implements guide town tracking, broader ordinary wrapped-map actor rendering and an original invulnerability display. Human testers verify campaign behavior; focused developer checks cover implementation and rendering.

The [native 0.4.2 instruction update](docs/FOUNDATION-MEMORY-RMW-2026-10-12.md) adds all24 supported memory increment/decrement, shift/rotate opcodes and accumulator increment/decrement. Two finite executions retain identical state and clocks with 263 newly native instructions in the sampled window; separate guide/combat rendering and paced audio pass. Companion remains 0.3.6. The [0.4.0 story guide](docs/FOUNDATION-STORY-GUIDE-2026-10-12.md) contains 42 pages in 14 sections through the ending. Owner and play testers verify campaign directions; developer checks focus on implementation, rendering and reported failures.

Full native/AOT execution, broader story/party/effect rendering and hardware coverage remain unfinished. Guide coverage does not establish automatic campaign event detection, permanent quest history or new objective pins. Current original execution and guarded renderer fallback remain authoritative.

## 1. Public first-run setup and packaging

Companion now connects ROM selection/validation, source-build progress and
cancellation, isolated profile adoption, explicit compilation status, title-first
launch and selected copied-save resume. Public Play no longer requires private
fixture/checkpoint data. XP/gold rates, guarded movement boost and keyboard/
controller hotkeys are editable in the launcher. Companion 0.3.5 adds an ordinary random encounter modifier alongside rewards and travel; Original View uses the original 100% check without rewriting the saved choice.
The [WIP release](https://github.com/rages4calm/secret-of-the-stars-companion/releases) now provides a ROM-free launcher/source ZIP, checksum and version manifest. Users still need their owned ROM and the documented development tools to build the game locally.
Source-profile updates now create verified new folders and retain old profiles
for selection-only rollback. A source-first package tool includes one
self-contained GUI, authored source and notices; native game and original data
stay excluded. Finish broader package/hardware checks and automatic GUI release
updates. Configured profile roots currently retain absolute paths.
Normal Setup now reproduces the reviewed expanded analysis using the authored
entry metadata; it needs no private gameplay recordings. Do not distribute
the ROM or generated game code.

## 2. Finish widescreen actors and difficult scenes

The [native 0.2.9 continuation](docs/FOUNDATION-INTERIOR-TOWN-DISPLAY-2026-10-11.md) qualifies two interior actor families with selected-resource, completed-packet and raster guards. Original input proves underground vertical and laboratory horizontal/vertical crossings in both directions. Walls prevent the underground horizontal walking route, so that axis remains host-only. Broader parties, effects and interior scenes still need original producers and separate qualification.

The [native0.2.7 continuation](docs/FOUNDATION-CONTINUATION-2026-10-11.md) authenticates selected original compound A0/A8 and Algos A8/B0 vehicle rosters, including overlap, descriptor phases, original slot order and restore. Unsupported contexts retain fallback; staged original allocations do not establish natural acquisition or campaign coverage.

The [native0.2.5 update](docs/FOUNDATION-VEHICLE-JOURNAL-2026-10-10.md) adds another original driving/parked vehicle family with original-producer, packet/raster, independent art and restore checks. Unknown contexts retain fallback; natural acquisition and fullcampaign remain open.

The [native0.2.4 bundle](docs/FOUNDATION-PRESENTATION-BUNDLE-2026-10-10.md)
authenticates selected overworld packet/raster/resource identity on both
horizontal and vertical axes in both directions. Original saved parked
vehicle allocations and original shadows widen under the same bounded
relation rather than two diagnostic coordinate tuples. Original-loader staged
checks cover eight allocations and eight directional seams; five allocations
show side art and three are valid no-side-art controls. Original travel proxies
remain in fixed center slots. Unknown/stale/unsupported contexts retain fallback.
Natural acquisition and full campaign traversal remain separate qualifications.

The [earlier0.2.1 foundation](docs/FOUNDATION-INTEGRATED-RELEASE-2026-10-09.md)
and [0.2.3 continuation](docs/FOUNDATION-CONTINUATION-2026-10-10.md) retain
their earlier installed guards and experimental scopes.

Extend coherent multi-party, reserved-slot, vehicle, effect and cutscene contexts.
Keep original activation/collision, exact center and fallback while each new
family qualifies. Broad terrain/OBJ overlap and subscreen/half-color contexts
remain incomplete. Resource enumeration does not certify a campaign.
The [staged assessment](docs/FOUNDATION-STAGED-PROGRESSION-2026-10-09.md)
retains the separate experimental provenance and original-loader recipes.
Natural Algos acquisition and later world-map story entry remain separate from
staged execution. Experimental build receipts stay refused by normal Setup.

## 3. Story guide and current advice

The full written story guide is implemented: 42 pages / 14 sections from David and the first StarCrest through the final battle and ending. It includes separate-party prerequisites, town settlers, warehouse transfers, Kustera shrine components and cooperative final mazes. Select switches Current / Guide; the configured directional game buttons browse pages and sections, and Game B closes. J / left-stick click remains the configurable journal opener.

The suggested section uses original current chapter 0-24, with selected earlier starting pages. This is a navigation aid, not precise automatic event detection. Browsing does not write guest progression or remember future completion after rollback. Game X separately selects a named guide town for the map. Current fine advice retains the original source/state predicates already verified in the [Kaja/Bonzley continuation](docs/FOUNDATION-KAJA-BONZLEY-2026-10-12.md). Read the [guide sources and coverage limits](docs/JOURNAL-GUIDE-SOURCES.md).

The owner and play testers verify campaign directions. Implement useful corrections from their reports without making exhaustive developer campaign replay a prerequisite for each content change. Additional automatic event-specific advice and objective pins still require original source/state evidence; possession, current party and permanent completion remain distinct. Durable quest history is future work and would need defined reset/load/rewind semantics.

The navigation map retains original area terrain, player position, towns and independently qualified destinations. Wider map/story rendering, two-party town changes and effects remain separate work. Game X explicitly tracks towns named on mapped guide pages using original entrance coordinates. No guessed route pins or exploration history are added.

## 4. Audio and presentation polish

Companion 0.3.3 adds exact Auto/720pâ€“4K window selection and original CRT/square-pixel/square-frame shape controls, preserving custom values and unrelated settings. The installed modal/audio repair uses genuine guest DSP prefill and one-shot keyboard rewind requests; nine modal routes pass. Separate pacing qualifies 15 distinct routes in 19 attempts: 13 passed initially, then the two failed routes and two controls passed unchanged-artifact repeats. Initial failures remain retained without an inferred cause. Extend finite scene/cutscene coverage and complete the separately recorded ROM-free package stage.

Keep enhanced original pixels and experimental widescreen moving toward a
consistent whole-game presentation. A replacement HD world/sprite pack is
deferred. Optional finer menu-frame art has only bounded coverage.

## 5. Continue automatic native execution

Extend the standard analyzer and faithful backend from authentic original
entry/mode evidence. Preserve hard data exclusions, unknown-call returns,
registered producer hooks, original instruction/bus timing and complete
checkpoint equality. Qualify new supported contexts with original/native
comparisons across both parties, town changes and story transitions. Published native keys and source certificates describe supported guarded contexts,
not a whole-game percentage. Continue from newly observed original paths; keep
source-only additions distinct from executed and exact-artifact-qualified work.

## 6. Player testing and focused developer checks

The owner and play testers verify the campaign, navigation directions, party
progression and evolving town during play. Report a checkpoint context and the
incorrect step when possible. Developers implement corrections and run focused
rendering, input, restoration and playback checks in isolated test profiles.

Physical controller variation, listening, long sessions and broad story/effect
coverage remain open. A manually complete guide and player-selected marker do not certify full campaign
execution or every renderer context. Keep observed failures and tested coverage
separate. Development checkpoints can be build-specific.
