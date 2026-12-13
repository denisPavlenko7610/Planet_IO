# Planet IO: GDD and development plan

Updated: December 8, 2026 (stabilization pass: host-owned world day in section 6.8, runtime organization in section
12, verification in appendix B); November 20, 2026 (rules audit, section 5; the November 18 update covered qualified
leaderboard records, cloud
upload queue and cleanup, section 7.2). Earlier
sections:
November 13, 2026. Implementation status was checked against the working tree, including uncommitted changes.
Code
being present does not mean a mechanic is verified; earlier test results are in the
[verification history](#appendix-b-verification-history-and-release-checks). Rows about size, speed, camera, food,
magnet and boost were updated on
November 16, 2026. The reference for game-feel decisions is Slither.io; the rule is recorded in
[AGENTS.md](../AGENTS.md). The scope of the update was reviewed on November 16, 2026: what we take, defer and drop is in
section 2.1.

This document describes the target design. Section 2 records the current implementation; deviations from the target are
marked next to each mechanic. Balance numbers and schedules are hypotheses for playtests, not measured facts.

## 1. Summary

The core is "agar.io in space": a planet can capture an opponent after 0.45 s of contact with at least 1.20 times the
victim's mass. Moons and
gravity add positional play and a way to hurt a bigger planet.

We keep the controls, food, bots, rooms and skins. Three main growth mechanics:

1. **Moons**: orbiting satellites instead of a tail. They give a small planet teeth and a big one armor.
2. **Gravity**: big bodies pull small ones; small ones use this for a slingshot.
3. **Evolution**: planet tiers (Asteroid → Planet → Gas giant → Star), with a pick of 1 of 3 perks on each tier.

Around them: cosmic events, a leader beacon with a bounty, and progression between runs (rank, stardust, missions).

One-line pitch: *"Slither.io where your tail is moons and your weapon is gravity."*

## 2. What exists now (facts from the code)

| Area            | Now                                                                                                                                                                                                                                                                                                     |
|-----------------|---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| Mass            | `Capacity` 0.08 → 8.0, start 0.08; square-root scale through mass 2, quarter-power scale beyond it (`PlanetSizeRules`)                                                                                                                                                                                  |
| Eating          | 0.45 s of sustained overlap at mass ratio 1.20; direct gain at most 10% of attacker mass; remainder drops as loot                                                                                                                                                                                       |
| Speed           | player 3.6 (boost 7.2), bot 3.0 on purpose (the player can always outrun a bot; section 5, November 20 audit); no mass penalty: a big planet is neither faster nor slower than a small one (as in Slither.io)                                                                                           |
| Camera          | base size 3.6, zoom = 3.6 × (mass / 0.08)^0.10 with delayed growth response, look-ahead of 16% of the size along the heading, +8% size while boosting                                                                                                                                                   |
| Boost           | max(0.004, 0.2% of mass) every 0.15 s, drops food worth 80% of the cost beyond the body edge (body radius + 0.3); the owner's magnet ignores its own drop for 1 s                                                                                                                                       |
| Border          | movement is blocked at the edge (`WorldBounds.KeepInside`); entering the zone costs max(regular boost cost, 8% mass); red vignette when close                                                                                                                                                           |
| Food            | 2000 ambient records plus bounded persistent drops and comet trails; binary snapshots and 10 Hz deltas; client-only pooled views, ambient nutrition x3, falloff 0.5, 16 migrating fields (45 s), golden 4% (×8); client-side visual ×1.2 × zoom^0.7, capped at ×3 (`FoodViewScale`), collider unchanged |
| Enemies         | pool of 20 bots, 3 personalities (Cautious/Balanced/Hunter), 4 intents (Roam/Forage/Hunt/Evade); Medium and Hard bots feed and use the magnet like the player (section 5)                                                                                                                               |
| Comets          | pool of 30, speed 2.5–3.5, damage 50% of victim mass, then the comet respawns elsewhere; permanent names, a visual tail, a limited food trail (new, needs playtesting)                                                                                                                                  |
| Network         | NGO + UGS Sessions, rooms by code (default 8, max 16), owner-authoritative movement                                                                                                                                                                                                                     |
| Meta            | 14 languages, skins (some for ads), rewarded continue (full pre-defeat mass and perks at the defeat location), leaderboard, minimap                                                                                                                                                                     |
| Tiers and moons | 4 tiers, two base moons at the first tier II milestone; server-side strikes, comet interception, ring clashes; HUD and camera account for moons                                                                                                                                                         |
| Gravity         | pull and slingshot in `PlanetGravity`; the owner simulates the player, the server simulates bots                                                                                                                                                                                                        |
| Perks           | 9 perks, server-side offer of 3 cards with a timer, pick screen in the HUD; compact top-docked choices and colored icon badges under the score                                                                                                                                                          |
| Leader          | ring, minimap highlight, bounty +25%; minimum mass 0.4, refreshed every 0.5 s                                                                                                                                                                                                                           |
| Progression     | rank (30), stardust, 3 missions a day, streak, results screen, FTUE, 12 skins (4 free); each new rank pays stardust 5 + rank                                                                                                                                                                            |
| Respawn         | 8 random candidates, the best by "food nearby + distance from bodies that can eat you" wins (`RespawnRules`)                                                                                                                                                                                            |
| Movement arrow  | open chevron, constant on-screen size (2.25% of screen height), outside the visible body with a half-marker gap; does not grow with the planet (`DirectionArrowRules`)                                                                                                                                  |
| Main menu       | on screen: nickname and planet (profile chip), personal best, Play, Online, mission and settings icons; app version at the bottom; rank is kept off the menu and shown on run results; nickname and skins live in the Profile window; quick play, room and code live in the Online window               |

### 2.1. Scope decisions (November 16, 2026)

Selection criteria. We take what (1) protects the player's first minute, (2) is needed to ship the update safely, or (3)
is
cheap and noticeably changes the feel. We defer anything that depends on art, plugins or metrics we do not have yet. We
drop what duplicates something that already works. The feel reference is Slither.io ([AGENTS.md](../AGENTS.md)).

**Taking into the update**

| What                                                                   | Why                                                                                                                                      | Phase |
|------------------------------------------------------------------------|------------------------------------------------------------------------------------------------------------------------------------------|-------|
| Full PlayMode run without failures, moon-reset regressions             | We cannot ship with a known death/continue defect; the reset exists in code, the tests are not confirmed                                 | 5     |
| FPS and traffic measurement on a weak Android device with 2000 food    | Data-only food is implemented; sustained device performance still needs measurement                                                      | 5     |
| Host/client check: replication, late join, reconnect                   | Rooms by code are part of the update; the 13 Nov report marks this Not Run                                                               | 5     |
| Smart respawn                                                          | The first minute after death decides "play again"; it used to be a random point, often empty or next to a big body                       | 6     |
| On-device tuning: camera, speed, food, magnet, boost cost, growth pace | All changed on 16 Nov without hands-on checks; boost cost and bot food parity retuned on 20 Nov                                          | 6     |
| Active perk badges in the HUD                                          | A perk with no indicator cannot be read, so counter-play is impossible                                                                   | 6     |
| Rank reward: stardust `5 + rank`                                       | The "death is a step forward" pillar; ranks without a prize are empty; about 600 over 30 ranks, less than half the price of 8 paid skins | 6     |
| Three new sounds: moon hit, tier-up, event warning                     | They used to be Kill/Hit at another pitch; sound is the main combat feedback                                                             | 6     |
| Threat ring: shape coding for color-blind players                      | Cheap; color used to be the only carrier of meaning (done without a setting)                                                             | 6     |
| AAB build, device smoke test, store listing and screenshots            | Release                                                                                                                                  | 7     |

**Deferring (after the update ships)**

| What                                               | Why                                                                                                |
|----------------------------------------------------|----------------------------------------------------------------------------------------------------|
| Server-side movement validation and Play Integrity | Needs a trusted backend; the game is peer-hosted, so no device can act as the server (section 7.2) |
| Cosmetics beyond skins, shop screen                | Needs art; for now stardust is spent on the 8 paid skins                                           |
| Reroll the 3 perk cards for rewarded               | A monetization experiment, after the first perk data                                               |
| Leader pointer                                     | The minimap beacon and the ring already exist; Slither.io has no arrows                            |
| Leader "burnout"                                   | Enable only if playtests show a snowball                                                           |
| Supernova on a tier III+ death                     | Decoration; events already produce loot rings                                                      |
| Deeper bot AI: slingshot, avoiding wells           | Bots already avoid moons; further work depends on playtest data                                    |
| External analytics SDK                             | Play Console gives D1/D7 and crash-free; funnels stay local (`LocalAnalyticsService`)              |

**Dropped from the plan**

| What                                           | Why                                                                                                                      |
|------------------------------------------------|--------------------------------------------------------------------------------------------------------------------------|
| "Solar system" teams                           | A separate game in scope: matchmaking, team balance                                                                      |
| "Solar flare" event                            | Three event types are enough                                                                                             |
| Destroying enemy moons with boost              | Moons already break on ring clashes                                                                                      |
| Gravity strength as a fraction of target speed | 1.4 u/s at speed 4.8 is about 29% against a 35% goal; retuning does not pay off                                          |
| Push-back at the border                        | Movement is already blocked, the mass loss and the vignette work; a push would be a second punishment for the same thing |
| Comet-name toggle                              | Names are now permanent; no separate setting is needed                                                                   |

Everything else in this GDD stays unchanged. The roadmap is in section 14.

**Status on November 16 (evening).** Implemented in code, not yet checked on a device: smart respawn, perk badges, rank
reward, a thick danger ring (shape coding instead of a color-blind setting), the small movement arrow, the main menu
split
into windows, three new sounds (Kenney, CC0: moon hit, tier-up, event warning), and the comet-name setting removed
(names
are always shown). Not done: Android measurements and host/client checks. Tests: EditMode passed 413 of 413 before the
comet changes. After these changes, 60 selected EditMode tests and 7 selected PlayMode tests passed (see section 6).
The last full PlayMode run passed 53 of 55, and `World_WormholeTeleportsOncePerCooldown` fails
regardless of speed.

### 2.2. Current parameters (quick reference)

The numbers below are the current code values; section 5 explains how each one was reached.

| Area       | Value                                                                                                                                                                                                                                    |
|------------|------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| Mass       | start and minimum 0.08, cap 8.0; square-root scale through mass 2, quarter-power beyond it                                                                                                                                               |
| Tiers      | I 0–0.35, II 0.35–0.8 (2 moons), III 0.8–1.4 (2), IV 1.4–8.0 (2); IV is the last tier                                                                                                                                                    |
| Eating     | mass ratio 1.20; 0.45 s contact; maximum immediate gain 10% of attacker mass; extra bounty and loot drop in the arena                                                                                                                    |
| Speed      | player 3.6 (boost 7.2); bot 3.0 (boost ×2, personalities 0.95–1.08); independent of mass                                                                                                                                                 |
| Boost      | max(0.004, 0.2% of mass) every 0.15 s; 80% of it drops as food; needs more than the starting mass plus one tick                                                                                                                          |
| Food       | 2000 ambient slots with a scattered minimum per sector; through mass 2, growth = food size × eater multiplier × 3 / (1 + 0.5 × mass); stronger falloff above 2; multiplier 0.015 for the player and Medium/Hard bots, 0.01 for Easy bots |
| Magnet     | base reach 0.2 at 5 u/s on top of the body radius; player, Medium and Hard bots                                                                                                                                                          |
| Moons      | 10% of the victim's mass per hit (minimum 0.004), 1 s shared immunity, the owner gains 50% of the damage; 2 durability, regrow 16 s; a comet breaks a moon at once                                                                       |
| Comets     | pool of 30 at 2.5–3.5 u/s; a hit takes 50% of the victim's mass; the comet respawns after any contact and cannot be destroyed                                                                                                            |
| Border     | max(boost cost, 8% of mass) on entering; players only, bots steer away                                                                                                                                                                   |
| Gravity    | pulls bodies up to 0.6 × its mass inside 3 × radius, up to 1.05 u/s                                                                                                                                                                      |
| Protection | 2 s after spawn, 5 s after a continue; players only                                                                                                                                                                                      |

## 3. Vision and pillars

Platform: Android, played with one thumb, sessions of 5–10 minutes, 3–5 runs in a row.

1. **Clear in 5 seconds.** Drag a finger, eat smaller ones, run from bigger ones. Everything else unlocks as you grow.
2. **Every decision costs mass.** Boost, perks, the border, comets: everything is measured in mass, and mass = size =
   score = vulnerability.
3. **The small can beat the big.** If that is impossible there is no drama and no viral clips.
4. **Death is a step forward.** After every run the player sees progress (XP, missions, unlocks) and taps "play again".
5. **Readable on 6 inches.** Silhouette, color and the threat ring say everything without text.

## 4. Game loop

| Scale        | What the player does                                   | Reward                                  |
|--------------|--------------------------------------------------------|-----------------------------------------|
| 5–30 s       | Moves to food, avoids big planets, risks boost         | Mass growth, a sense of motion          |
| 1–3 min      | Reaches a tier, picks a perk, hunts or hides           | New moon, new perk, camera scale change |
| 5–10 min     | Becomes the leader or dies                             | Bounty, loot, run result                |
| Between runs | Looks at the results, spends stardust, takes a mission | Rank, cosmetics, daily streak           |

Food/comet balance revision (November 16, 2026; the ambient count later became 2000 slots, see section 2): reduce
ambient food from 2250 to 1800 (-20%) and
multiply regular and golden food nutrition by 2 for both players and bots. Golden food remains 4% at x8
relative to regular food; boost drops and kill loot retain their exact mass budgets. This raises the total
ambient mass budget by 60% while clearing some visual clutter. As in Slither.io, feeding must show visible
progress; faster growth is the user's explicit preference. Movement, magnet and size curves stay unchanged.
Re-measure the section 4 milestones with the controlled playtest and retain the human-play caveat.

Maximum mass revision (November 16, 2026): raise the player and bot cap from 2.0 to 8.0.
With the existing area-based curve, the maximum body diameter doubles relative to the old cap and is
10 times the starting diameter. Mass 2.0 becomes an intermediate growth milestone; tier IV still starts
at 1.4 and retains six base moon slots. Keep the camera curve, movement speed and growth falloff.
This follows Slither.io's continued growth after the early progression milestones; the finite cap is a
practical match-size bound. Check camera framing and repeat the growth probe at the expanded cap.

Target pace to verify (hypothesis, revised on November 20, 2026 for the x3 food and the 0.5 falloff): mass 0.35 in
45–60 seconds, 0.8 in 2–3 minutes, 1.4 in 4–6 minutes, 2.0 in 6–8 minutes of active feeding with bots and comets on (the
earlier 1 / 3–4 / 6–8 / 8–10 minute targets predate the food changes). Tier-ups every 1–3 minutes should give a regular
perk pick.

November 16 camera/perk verification: 53 selected EditMode and 5 selected PlayMode checks passed.
A controlled nearest-food probe reached masses 0.35 / 0.8 / 1.4 in 21.6 / 106.4 / 242.8 simulated seconds,
then plateaued at 1.457; the pilot did not establish continuous feeding to 2.0. This does not validate the
human-play pace targets. Details and
limitations: [growth verification notes](#appendix-b-verification-history-and-release-checks).
The later food/comet revision passed 89 selected EditMode and 6 PlayMode checks: its cap-2 probe reached
2.0 at 282.9 s. With cap 8, 35 additional EditMode checks passed and a repeat probe reached 0.35 / 0.8
at 12.3 / 44.6 s before plateauing below the cap at 1.0601; late-game feeding remains unverified.
Both probes use randomized fields and cannot establish human-play milestone averages. A later instrumented run
explained the plateaus: the pilot stalls on a food that lies inside its body but was never eaten (no trigger enter
event), not on a global food or speed problem; see Appendix B for the probe method and limitations. The server-side body
sweep
described in section 5 removed these stalls: four probe runs showed none and reached masses of 3.75 to 4.20 at 600 s.

## 5. Comparison with Slither.io

### Arena readability and counterplay proposal (December 1, 2026)

Implementation pass 1 covers persistent food, sector coverage and the black-hole event. Food that is already
visible stays until collected or absorbed by the black-hole event, with uncollected player death loot still reversible on continue. The server
maintains 2,000 ambient slots, up to 90 separate persistent comet pellets, and separate budgets of 2,048
records each for boost drops and loot. At saturation, new dropped nutrition waits in one queue entry per
source and sector, then appears as a single pile when a slot opens. Continue can subtract its own portion
while the pile is pending or uncollected. Food fields affect future placement, with one scattered baseline
pellet per sector and replacement priority for empty sectors before rich-field quotas. Existing bots can
still forage in rich fields. Travel-time targets, bot distribution, food silhouettes and the balance/HUD
changes remain proposed below.

During a black-hole event, food inside the moving core is absorbed instead of being deflected. Ambient food
is replaced elsewhere as after a normal pickup; dropped and comet-trail food is removed. New food and magnet
movement are not excluded from the core, and clients render food at its authoritative position. The visual
uses a dark disc, a stable amber horizon, rotating accretion arcs, inward dust and a faint violet gravity
outline. At the end, the event drops its existing reward around the former core in four piles.

Verification: 616 EditMode and 101 PlayMode checks passed. The black-hole effect was inspected through
the in-game camera at the starting zoom. Encounter times across a live match remain to be measured.

Implementation pass 2 tests slower late growth and timed capture. Above mass 2, the body uses a
quarter-power curve and the magnet adds no further reach from body size. Wild food (including gold)
uses stronger falloff above 2. Dropped mass from outside the player's own boost trail also loses
efficiency above 2. A core kill immediately grants at most 10% of the attacker's mass before the kill.
The remainder, including any unused gain at the cap, drops with the victim's regular loot.

A core capture requires a 1.20 mass ratio and 0.45 s of uninterrupted contact. An orange-to-red ring
around the target shows progress. Separation, lost eligibility, or a moon hit from the target on
its captor interrupts the attempt and gives the target 0.25 s before another capture can begin.
The server applies the same timing to humans and bots. The live cap stays at 8 during this pass
while the candidate is tested. The extra replicated capture state increments the room protocol to
`planet-io/7`.

The December 1 ten-minute automated nearest-food runs ended at mass 3.79 with cap 8 in the controlled
arena and 3.53 with cap 16 and bots, comets and events enabled. First reach of mass 2 was 216 s and 134 s,
respectively. Neither run reached 4, 8 or 16. The arena conditions differ, so this is a pacing check and
cannot isolate the effect of the cap. Both runs used a scripted pilot without boost or perks. Keep the live
cap at 8. Revisit the cap after observing human runs that regularly reach 8.

Verification: 618 EditMode and 103 PlayMode checks passed, in addition to the two explicit growth trials.
At the candidate cap, the game camera kept the full moon orbit in view at 16:9 and 9:16. The escape test
confirmed that a player can boost out of an ongoing capture by a bot with triple the player's mass.

Implementation pass 3 gives each life two moons at the first tier II milestone. Later tiers and
temporary mass loss do not change the base count. Heavy Moons adds one slot. Broken moons show a hollow
marker to their owner while they regrow. A full restart resets the milestone. Continue restores the
unlocked orbit with the same perk choices.

Offers favor a mobility, combat and harvesting option whenever all three are available. Escape Burn
gives 12% more boost speed and a 25% shorter boost turn response time at 35% higher boost cost. This
uses the existing hold-to-boost input. Wide Orbit makes the ring 25% wider and 25% slower. Surveyor
marks a dense nearby food sector on the minimap and reduces the magnet's extension by 25%.
Offers retain their 10-second choice window and the existing live-arena behavior.

The Planet button and leaderboard share a drawer, with the leaderboard initially shown. The Planet
tab shows mass and cap, effective movement and boost speeds, total magnet reach, ready moons, owned perks
with their tradeoffs and the next unearned offer or queued choices. It updates only while open.
The moon milestone and offer progress add replicated state, so the room protocol moves to planet-io/8.

Initial verification passed 620 EditMode and 105 PlayMode checks on Unity 7 a22. On December 4, Unity 7 a23
loaded and compiled from the Hub with the built-in script compiler and Addressables 4.2.0. The Planet drawer
PlayMode check passed, including tab switching, live stat values, owned perks and the Surveyor marker.
The final scrollbar style was inspected in the game view.

The controlled a23 pilot selected Wide Orbit and Surveyor at tier II, 25.6 simulated seconds into the run.
It reached 0.8 at 100.1 s, 1.4 at 166.1 s and 2.0 at 245.5 s. After 600 simulated seconds it reached
mass 3.7372 and had not reached 4 or the cap of 8. This was a nearest-food pilot without boost or active
opponents or hazard collisions. An earlier live trial ended before tier II, so the controlled run measures
feeding pace with the perks and leaves their effect in competitive matches unverified.

The following proposal includes the decisions implemented above and the remaining playtest targets.

1. **Keep food that players can see.** Slither.io's trail and death food give players something they can chase
   and contest. In Planet IO, boost drops used to expire after 10 s, death loot after 20 s, and a comet could
   teleport an existing ordinary pellet into its trail and later return it to an ambient field. Remove time-based
   removal and live relocation. Eating consumes the pellet and opens a slot for a replacement. Field migration
   changes future spawn weights. Let comets place new trail pellets from open slots in a dedicated budget.
   Use fixed sector budgets for transient sources. When a budget is full, merge new nutrition into a nearby
   same-source pile with a visible size update, or queue the budget in that sector until space opens. Reserve
   capacity for death loot so boosting cannot crowd it out. Keep each death drop attributable until the continue
   decision resolves, so continuing cannot remove other players' food. Verify nutrition conservation and a bounded
   replicated record count over a long match.
2. **Give quiet stretches a destination.** Start with the existing 20 bots. Refill depleted sectors from consumed
   ambient slots, with a baseline spread of small pellets between richer fields. Move bot respawn and forage
   weighting toward underserved sectors while preserving the existing safe spawn distance and avoiding bot piles.
   Add one testable interaction: a comet deposits a visible line of food behind its safe trailing side. Use the
   minimap to hint at a nearby rich field only when the player has been out of food range for several seconds.
   Measure the median and 90th-percentile travel time to the next reachable pellet, bot or event in both sparse
   rooms and solo play. Start by aiming for a median under 3 s and a 90th percentile under 8 s. Fields and moving
   comets are Planet IO additions that give players a choice of routes through a large arena.
3. **Make the black hole readable.** The moving event already has a damage core and a wider pull zone. Render a
   dark center, rotating amber and violet accretion arcs and a few inward dust streams. Keep a stable, bright
   boundary for the damage core and a thin, dim outline for the pull zone. Fade the dust at the horizon and
   reduce motion in the existing accessibility settings if available. Food intersecting the moving core is
   absorbed; do not deflect it or exclude it from spawn and magnet paths. Keep the gravity zone usable for
   slingshots. Move the
   end-of-event loot into an announced ring outside the former core, with room to approach from several directions.
   This hazard is a Planet IO addition, with a safe outer route and a clear risk boundary.
4. **Make mass visible.** Ordinary food already gives nutrition proportional to its size. Gold uses an additional
   ×8 modifier, while boost drops and death loot carry explicit mass. Use three silhouettes for wild food (dot, shard,
   cluster), a gold core for bonus food and a distinct debris shape for dropped mass. Derive debris
   size from its nutrition and use one zoom scale across tiers. Show the actual gained mass after falloff and perks
   for gold and large pickups, batching nearby pickups so numbers stay legible.
5. **Extend the late game without accelerating it.** Test a mass cap of 16 after tuning growth at cap 8. Preserve
   the current body curve through mass 2, then test a radius proportional to (mass / 2)^0.25 above that point,
   anchored to the radius at mass 2. Cap the magnet's extra reach from body size at its mass-2 value and retain
   perk effects. Keep normal movement speed independent of mass. Use the current falloff through mass 2 and
   strengthen it above mass 2. Tune ordinary and gold food together. Cap direct hostile absorption at 10% of the
   attacker's pre-kill mass, with excess in contestable loot. Recovery from the player's own mass drops and
   rewards from hostile loot should be distinguishable before tuning either. The softer size curve and
   contestable payout preserve usable arena space and keep the leader from compounding every win.
6. **Give the smaller planet a chance to respond.** Replace instant core capture at 1.08× with an initial
   test at 1.20× and 0.45 s of sustained overlap, with a visible capture ring. Breaking overlap or landing a
   moon hit interrupts capture. Apply one short capture recovery window to the victim after an interruption.
   Preserve spawn protection. Use the same capture rule for players, bots, aim cues and threat indicators.
   Slither.io gives a small opponent positional counterplay through its tail, so Planet IO uses moon timing
   and escape through short contact windows. Measure escapes, repeat attempts, boost cost and kill time
   across 1.1×, 1.3× and 3× mass matchups before increasing the cap.
7. **Give moons and perks independent jobs.** Grant two moons at tier II as a permanent milestone for that life.
   Explain that they intercept comets and create an opening against bigger planets. Stop adding slots at
   subsequent tiers. Heavy Moons can add a third slot as an explicit specialization. Keep broken-moon recovery
   visible on the orbit so players can tell how many are ready. Tiers II–IV each grant one perk choice per life.
   Put the queue of choices and the next threshold in the stats panel. Provide at least 10 s to choose and
   keep the arena active while the offer is open. Display the tradeoff on each card and the resulting values in Planet.
   Prototype three tradeoffs using existing verbs: Escape Burn improves boost steering response but raises its mass
   cost, Wide Orbit extends moon reach but slows orbital rotation, and Surveyor highlights rich fields but
   weakens the magnet. Offer at most one option from each play style in a draw when the pool allows it.
8. **Keep the HUD compact.** Leave mass, tier progress and boost feedback in the default HUD. Add a small Planet
   button beside Leaderboard. Open one shared drawer with Planet and Leaderboard tabs. Planet shows current mass
   and cap, effective movement and boost speeds, magnet reach, ready and total moons, and selected perks with
   their penalties. Show the next perk milestone there and pulse the Planet button once when a choice is ready.
   Use the existing localized UI Toolkit layout and verify portrait and landscape touch targets.

Release order: food, arena density and black-hole readability first. Then test capture, moons and progression
together. Add the stats drawer when the new values can be shown from the same rules that apply them. Keep
food, size, movement and camera rules in Runtime/Core with EditMode coverage. Repeat the section 4 growth
measurement with bots and comets enabled after each size, speed, zoom or magnet change. Record time to each
tier and mass 2, 4, 8 and 16, and inspect camera framing in a real match before promoting the new cap.

### First playtest feedback release (November 25, 2026)

- Put a large planet preview in the profile, with previous/next controls and an explicit select, stardust purchase,
  or rewarded unlock action. Keep the current catalogue and ownership. New unlock conditions are a separate release.
- Give missions a visible entry and keep the personal best distinct from progression rank. Show rank on run results,
  not on the main menu; make mission progress, rewards, claim state and the daily reset clear.
- Identify the source and actual amount of damage in the HUD. Keep normal boost spending separate from damage
  feedback. Keep existing threat rules and mass-independent movement, following Slither.io.
- Give the three evolution cards 10 seconds and mark the first card as the fallback. Use the same countdown in
  solo and online play so the arena keeps moving in both modes.
- Remove the five-minute Blitz mode to simplify the main menu and keep solo play focused on untimed runs.
- Replace timed first-run hints with encounter lessons in Play with Bots. Use UnityTemplates Tutorials to persist
  each acknowledgment. Show movement on entry, then food, bots, comets, black holes and the first rank-up when
  encountered. Pause solo play while a lesson is open. Leave online play and existing completed
  tutorials alone. Resume incomplete lessons across bot runs and allow the player to skip the tutorial.
- Use separate playlists for the menu and arena, rotating on track end and scene re-entry without restarting
  the active track when the same scene is reported again.
- Defer food and movement balance changes until live Android measurements. Defer gameplay passives, revised
  unlock thresholds and store purchases to later releases.

Movement indicator revision (November 17, 2026): use a small open chevron with two strokes,
soft white at 75% opacity and a subtle dark edge. Its longest dimension stays at 2.25% of screen
height through growth, camera zoom and boost. Place its center beyond the larger of the body collider
and visible sprite radius (including 12% outline clearance), plus half the marker and a half-marker gap.
Unlike Slither.io, the planet has no head to communicate its heading, so retain this minimal direction cue.
The marker rotates with movement and renders on the Player sorting layer, above world rings.

Leader ring clearance (November 20, 2026): the gold leader beacon ring sat outside the arrow's clearance
radius and covered the marker. Shrink the ring margin from 1.3 to 1.2 of the body radius, and when the ring is
visible place the marker beyond its outer edge (including the pulse) plus the half-marker gap, so the cue is never
hidden by the ring. The ring sprite and thickness stay shared with the other world rings.
Its size stays constant during boost.

Food replication implementation (November 17-18, 2026): replace per-pellet network objects with a server-owned
FoodWorld table and spatial grid. Keep 2000 ambient slots and separate records for drops and comet trails. Every record
has a generation-qualified handle. Claims, respawns,
new drops, magnet motion and black-hole absorption mutate the table.
Clients receive a versioned binary snapshot followed by bounded reliable delta batches at 10 Hz; only
changed records are sent. A scene replication service requests a new baseline on late join or after a replication gap,
rejects stale epochs/revisions and repairs gaps. Full-world replication is deliberate at this scale;
camera culling remains local. Render only visible food through a shared sprite/material and pooled local
views, including on the graphical host. Dedicated servers create no food renderers or food physics bodies.
All food queries (body pickup, inside-body sweep, magnet, bots and smart respawn) use the grid.
Magnet motion stays within the arena bounds; coordinates keep full float precision on the wire to avoid
quantization changing collection geometry. Client records use 26 bytes plus bounded packet headers.
Magnet positions remain authoritative and replicate only while changing; clients interpolate corrections.

A joining client requests the food baseline after its Game scene registers the food message handler.
The host sends the full table on that request and starts sending deltas to that client. Clients retry
after a snapshot stalls or fails validation. During match startup, a connected guest has 15 seconds to
receive its first valid food snapshot after initializing the Game scene. If the deadline expires, the guest
returns to the menu with a session error. Snapshot repair during an active match keeps its existing retry behavior.
The receiver assembles the table in a staging world using the snapshot token, epoch, baseline revision,
and sequential record offsets. It publishes that world once the end packet's checksum and record counts
match. Live record updates and eat effects share one revision sequence on the reliable ordered channel.

Movement, growth, food sizes, nutrition, field distribution, magnet reach/speed and the 2000 ambient count
remain unchanged. Re-run growth measurements because query scheduling and magnet integration change.
The host flushes changed records and eat effects at 10 Hz and sends no idle food packets. Batches hold up to
32 records. The NGO integration test measured 108,161 application payload bytes for two 2,000-record
snapshots plus the tested movement and respawn deltas.
Physical-device checks remain open for sustained frame rate, heat, battery use, and multiplayer traffic.

Balance and damage feedback revision (November 17, 2026): player movement is 4.0 u/s, boost 8.0,
and the base bot speed is 3.0. Speed remains independent of mass; perk and personality modifiers remain.
Gravity pull is reduced proportionally from 1.4 to 1.167 u/s so slowing movement does not strengthen traps.
Ambient food nutrition increases another 50% (the base multiplier becomes x3); boost drops, kill loot and
comet food retain their exact budgets. Ambient growth falloff becomes 0.5 instead of 1.0, keeping food
useful late in a run. These are tuning hypotheses: measure the section 4 milestones again; the first
evolution target is 45-60 seconds of human active feeding, with noticeable growth within 10-15 seconds.
The area-based body curve and mass cap 8 stay; camera growth exponent becomes 0.10 instead of 0.15,
preserving moon framing and delayed zoom. Doubling mass gives about 32% more settled screen diameter.
The existing 10x physical diameter range should be assessed before expanding the cap to 16.

Moon counterplay: a core hit removes 10% of the victim's current mass (minimum 0.004), with the existing
one-second shared immunity. Moons have two durability and take 16 seconds to regrow. A ring clash spends
one durability on each contacting moon, publishes broken moons immediately, and still knocks both bodies
back without core damage. Only contacting moons take damage. This fixes the previous implementation where
clashes never wore down the defensive ring. It intentionally adapts Slither.io's positional vulnerability:
larger bodies retain a direct-contact advantage, but cannot keep an inexhaustible ring by colliding with rivals.
Medium balanced/hunter bots and Hard bots may make bounded moon raids on larger targets up to 3x their mass
when their moon reach extends beyond body contact. They retreat after taking damage, exhausting their moons,
or committing for 1.5 seconds, then wait 4 seconds before another raid. Easy and cautious Medium bots keep
their defensive behavior. Hazards and spawn protection take priority. Test a smaller planet's actual ability
to land hits through broken rings; do not treat increased damage as proof of competitive balance.
This brings moon attack AI into this update's scope. Leader burnout remains deferred.

Damage feedback is driven by confirmed server damage, separately from boost expenditure and capacity resets.
Local hits produce a brief red edge flash over the existing border warning, a restrained camera shake scaled
to view size, and a red floating negative score number at the planet. Numbers use the same mass-to-score
conversion as the HUD, rise, pop and fade on unscaled time, and coalesce rapid hits to avoid clutter.
The existing UI animation loop supplies easing; no tween package is currently installed. Damage also keeps
the existing hit sound and haptics. Spawn/continue resets and boost expenditure must not trigger hit feedback.
Clear transient feedback when changing player, reviving, disabling the HUD or opening results.
Verification includes real comet/moon/border hits, healing and boost exclusions, late-game camera framing,
growth pace, rule tests and PlayMode combat. Human/mobile feel and the tier-II vs tier-III 1-in-5 goal still
require hands-on playtesting.

Verification: 534 project EditMode checks passed. Selected PlayMode checks passed for damage feedback,
moon clashes/strikes/protection/continue, bot raid retreat, difficulty damage, camera growth and actual movement.
The 600-second feeding probe ended at mass 5.423. This verifies implementation, not human competitive
balance.

Appearance and localization revision (November 17, 2026): remove manual planet color selection from the
Profile window, profile persistence and cloud sync. Player skins render with a neutral white base tint,
including after respawn; temporary boost and protection effects remain. Old saved
color choices are ignored without resetting nickname, skins or progression. Skin selection remains the
cosmetic control, adapting Slither.io customization to textured planets whose artwork is damaged by tinting.
Gameplay layers the `Background.svg` gradient, `Stars.svg` star field, `Grid` and `Planets.svg` artwork in the scene.
The SVG layers use a URP shader that samples the imported vector gradient atlases. The star field uses screen blending
to preserve the colored highlights over the backdrop. The backdrop and planet artwork use premultiplied alpha.
The grid uses its tiled sprite between the star field and planet artwork.
The main camera's far clip plane must include those sprites at z=0; the camera clear color is not a background image.
Localized buttons keep horizontal space inside their artwork and wrap within a readable bounded font size.
The 14 UI locales use consistent terms for planet evolution, ranks, satellites, perks, and stardust. Perk descriptions
identify the affected stat and the source of each effect. The named defeat result uses cause-neutral wording because
both eating and lethal strikes can attribute the defeat to another planet.
Settings labels wrap and rows grow; controls must leave space for longer translations. Profile, online
and mission windows scroll when their content exceeds the available height. The results panel wraps its
columns and scrolls on narrow screens.

Verification: 1,134 localized button cases fit at a readable 20 px font in Editor layout checks across
14 locales and 1280x1080, 1280x720 and 720x1080 viewports. Screenshots confirmed the Russian settings
and French narrow results layouts. Localization, menu structure, profile persistence/recovery, cloud
save and remaining owner-RPC checks passed. The PlayMode spawn-protection scenario passed with a
neutral white body tint. Android hardware and independent network peers were not checked for this revision.

Bot difficulty (November 16, 2026): Settings offers Easy, Medium and Hard, persisted with Medium as the default.
In SinglePlayer, changes take effect on the next AI decision. In multiplayer, the host's
selection at room creation becomes a shared room property; joining clients cannot override it. Online settings
show that shared value with the selector locked for the current match. The host may choose a new value before
creating the next room.
This explicit difficulty choice adapts Slither.io's opponents to a primarily solo audience.
Easy bots react every 0.75 s, have shorter awareness, do not lead targets and use brief defensive boosts.
Medium bots react every 0.4 s, lead targets slightly and boost to escape or close a safe pursuit.
Hard bots react every 0.2 s, look farther, intercept targets and use longer, more frequent tactical boosts.
All difficulties retain the same base movement speed and existing personality variety; mass never increases speed.
Bots evaluate other bots as prey/threats as well as visible, unprotected players, prioritize danger over feeding,
avoid borders and prefer nutritious nearby food. They cannot target hidden planets or spawn-protected players.
Boost replaces the previous free hunting/evasion speed multipliers: 2x speed, 0.004 mass per 0.15 s,
80% returned as food behind the bot, with the same own-drop magnet grace and starting-mass floor as players.
Boosting is bounded by duration/cooldown and reserve mass; hunting boosts stop if the prey is no longer edible.
The visual boost tint is replicated. Respawn clears boost and tactical state. Re-measure section 4 growth pace
after this speed/food economy change; automated checks alone do not validate human-play milestone targets.

Difficulty damage revision (November 16, 2026): Easy/Medium/Hard multiply solo-player incoming damage from
comets, moons, borders and map hazards by 0.75/1/1.25. Boost cost, eating eligibility, mass-to-speed rules,
spawn protection and healing remain unchanged. Bots take 1.25/1/0.85 incoming damage and deal 0.8/1/1.2 moon
damage at the room's difficulty in every mode. These are bot attributes; multiplayer players retain the normal
damage rules and PvP moon damage. Multipliers compose when a bot attacks a solo player.
Death loot remains 60% of the victim's remaining mass in 4-30 food pieces at the death location; continue
discards that life's drop as before.

Online rooms use a player host. The match ends when the host leaves or disconnects. Guests return to the
menu with the room-closed status. An interrupted active run earns no rewards, and previously committed
progress is retained. Room codes, Quick Play, late join and the local solo host use the same gameplay as before.
A guest leaving does not end the match. At the current player population, maintaining world snapshots and
restoring a peer-hosted arena adds more complexity than the continuity it provides. The arena has 20 bots
to give solo players and small rooms more encounters while keeping the existing food budget.

Verification after the difficulty damage/room revision: 464 EditMode checks and 8 selected PlayMode scenarios
passed. The scenarios cover real boost velocity and cost, difficulty persistence, comet/moon/border damage,
death loot from both a player and an eaten bot, moon immunity, continue loot cleanup and black-hole behavior.
The preceding full PlayMode run passed 61, failed the already reproduced wormhole cooldown assertion and
skipped 2 (the explicit feeding probe and a skin purchase on an already-unlocked profile). The explicit feeding
probe was run separately: masses 0.35/0.8/1.4/2 at 12.0/49.3/130.8/224.9 simulated seconds; mass 2.9087 at
600 s, with a late plateau and no reach to 4 or 8. This is not a hands-on pace or active-bot balance validation.
Room difficulty metadata and PvP damage isolation passed rule tests; independent network peers and Android
hardware were not tested.

Food inside the body (November 16, 2026): food is eaten on the trigger enter event, so a food that ends up inside a
planet's body without a new enter event (a respawn or a magnet pull landing inside the body) used to stay uneaten while
the body kept overlapping it. The server now also sweeps every combat-active planet, player or bot, every 0.1 s and eats
any unclaimed, non-immune food overlapping the body circle through the same claim and growth path as a trigger enter,
so nothing is counted twice. Slither.io eats on overlap with no such gap. Growth per food, magnet and speed are
unchanged; the sweep only removes the missed pickups. Re-measure the section 4 growth pace after this change.

Growth readability (November 16, 2026): keep area-based body growth and equal movement speed at every mass.
Reduce the camera zoom exponent from 0.28 to 0.15: doubling mass should increase settled screen diameter by
about 27%, and growing from 0.08 to 2.0 by about 3.09 times, unless moon framing requires a wider view.
Hold growth-driven zoom for 0.35 s, then ease outward over 0.9 s; continuous feeding must not restart the hold.
Shrinkage and a minimum view required for moons bypass the hold. Moon framing accounts for aspect ratio and
look-ahead so the ring remains visible in portrait and landscape. This is a deliberate adaptation of Slither.io's
zoom-out: a round planet needs a stronger screen-size cue than a snake's growing tail. Re-measure section 4's
feeding pace in Play Mode and report actual results separately from targets.

Feel and HUD revision (November 18, 2026): reduce player cruise speed from 4.0 to 3.6 u/s and
boost from 8.0 to 7.2 u/s; retain equal speed at every mass and the existing gravity/speed ratio.
Ease steering over 0.18 s with a 360 degree/s limit. This slower response is a planet-specific comfort
adaptation of Slither.io steering requested after playtesting. Ease body growth continuously toward its
area-based target (95% in 0.45 s), including consecutive food pickups, with no overshoot. The visible
body and collision radius grow together; mass, score and eating eligibility update immediately. Damage,
initial spawn snaps to their correct size to avoid a stale large hitbox.
Keep the camera curve and food economy. Re-measure section 4 milestones after the speed/size change.

The minimap must reject non-finite initial layout dimensions before caching marker coordinates; otherwise
markers can remain stuck in the corner after the first layout. It must preserve the 440:296 world aspect ratio,
keep edge markers inside its bounds, and draw
the local player last with a white outline even when they lead. Gold still marks the leader; event
markers use a square shape. Retain a 264 logical-pixel joystick base, 108-pixel knob, 78-pixel travel
and 20% dead zone: this keeps the knob inside the ring. Floating remains the default; fixed and mirrored
controls stay supported. Increase icon button hit areas to 104 pixels, stepper buttons to 96 pixels,
and toggle hit areas to 88 pixels while retaining the 60-pixel switch graphic. Text links receive an
80-pixel minimum touch height. Verify menus, settings and HUD in portrait and landscape in the Editor;
physical comfort and gesture-navigation clearance still require device testing. Align the three main menu
controls to a shared width and use equal side insets for the arena HUD. Keep modal backdrops full-screen
and center their cards within the safe area, with vertical scrolling when the content is taller than the
available space. UI aspect-ratio tests account
for up to one physical pixel of dimension rounding when UI Toolkit snaps rectangle edges to the pixel grid.

Planet nicknames (November 17, 2026): reduce player and bot nameplate font size from 5 to 4.25 (15%)
at the user's request to keep labels less prominent beside planets. Retain the existing size-dependent scaling.
Further reduction (November 20, 2026): lower player and bot nameplate font size from 4.25 to 3.19 (25%)
at the user's request. Comet labels are unchanged.
Constant label size (November 20, 2026): the player and bot nameplate no longer grows with planet mass. Its
on-screen size stays constant at every camera zoom (`NameplateRules`, 0.55 label scale at the 3.6 base zoom,
matching the old starting size), and its gap to the visible planet edge scales with zoom so the name never overlaps
the body. This also matches Slither.io, where the name tag does not balloon with the snake.

Perk presentation (November 16, 2026): place the three choices in a compact top dock inside the safe area,
below the top HUD controls, keeping the center and bottom thumb zones clear. Each choice uses a distinct icon,
a localized name and a short localized effect/cost summary. Reuse those icons for active perks. Keep the
countdown and server-authoritative selection. Solar Sail retains +12% movement speed and -10% food;
Ion Trail additionally gives +15% boost speed, retaining its damaging trail and +25% boost mass cost.
Its visual warning uses thin orange sparks aligned with the planet's heading, fading over the trail's two-second
lifetime.
Speed bonuses depend on chosen perks, never mass; these are deliberate progression choices beyond Slither.io.

Controls (November 16, 2026): the floating joystick stays the default. Settings have a persisted "Fixed joystick"
toggle:
the base is pinned to the bottom corner of the chosen side (it honors "Joystick on the right"), the stick deflection is
limited to a radius, and the base does not follow the finger. A touch in the control zone sets the direction relative to
the pinned center; releasing or cancelling the touch zeroes the input. Switching the mode applies immediately and resets
the current touch. This is an extra mobile-comfort setting added at the user's request; the core Slither.io principle
(finger sets the direction, a second finger boosts) holds in both modes.

Floating joystick (November 18, 2026): the base appears under the first touch (kept inside the control zone) and stays
there until release; it never follows the finger. The knob tracks the finger and is clamped to the travel radius; the
direction is the vector from the base center to the finger, so dragging past the ring keeps steering without moving the
base. This is the Slither.io behavior; the earlier drag-the-base-along variant was removed at the user's request.

Desktop WebGL steering follows the cursor, as in Slither.io. A small dead zone around the planet
holds the current heading to avoid erratic turns near the planet. WASD and the arrow keys also
work. Keyboard input takes over until the mouse moves again. All steering uses the same smooth
turning and continued forward movement. Boost stays on Space so clicking the arena UI cannot
trigger it.

| Slither.io                    | Planet IO now                                            | Planet IO target                                 |
|-------------------------------|----------------------------------------------------------|--------------------------------------------------|
| Tail body                     | Orbiting moons                                           | Tune positional combat                           |
| Enemy hits your tail and dies | A moon touch hurts and knocks back                       | Verify a small player can beat a big target      |
| Encircling (circle kill)      | Moon ring and gravity                                    | Verify the encircling tactic                     |
| Boost costs length            | exists; ion trail is a perk                              | Develop trail cosmetics                          |
| Loot on death                 | exists                                                   | Keep; add a "supernova" for big planets          |
| Crown for the top 1           | Leader ring, minimap beacon, bounty                      | Add a pointer toward the leader                  |
| Skins                         | planets                                                  | Planets + moon sets + trails + explosion effects |
| Speed independent of length   | equal for all masses                                     | Keep; EditMode test for the invariant            |
| Zoom out while growing        | power-law zoom 0.10, delayed growth response, boost zoom | Tune in playtests                                |
| Food readable at any zoom     | visual ×1.2 × zoom^0.7                                   | Tune in playtests                                |

Principle: decisions about game feel (speed, camera, size, food, boost) are checked against the best practices of
Slither.io and similar genre games; any deviation is recorded here. The rule is recorded in [AGENTS.md](../AGENTS.md).

Comets are a deliberate addition to the Slither.io reference: a predictable moving hazard creates the choice "avoid it
or
follow it for food". We keep the names at the user's request, with labels about 25% smaller. The trail uses a separate
budget of small pellets and leaves visible ambient food in place.

Services decision (November 17, 2026): all ads are player-requested rewarded video. Unlike Slither.io's
between-run advertising, Planet IO has no automatic ad placements or paid ad-removal option, at the user's
request. Restarting a run never shows an ad. Rewarded gates retain their existing limits: continue once per life,
with other available rewards requested individually. Review prompts appear only after a rank-up. Global lists
are best-effort because Planet IO has no trusted score server (section 7.2).

Rules audit (November 20, 2026): the GDD was checked against the code; the holes and unequal conditions found, and the
decisions taken, are recorded here before the code is changed.

- Planet contact: eating a planet used to fire only on the trigger enter event, so a planet that grew past the 1.08
  ratio, or a victim whose spawn protection or Ablative Crust ended while the bodies still overlapped, was not eaten
  until they separated and touched again (the same gap the food sweep closed). The server now also checks the overlaps
  of
  every combat-active planet every 0.1 s and runs the trigger-enter eating path, with the same protection rules.
  Slither.io eats on overlap with no such gap.
- Comets after the November 20 update (a contact removes the comet and the server respawns it elsewhere; a moon
  intercepts it and breaks at once): the damage stays at 50%, because a comet now hits at most once and the earlier
  worry about stacked hits is gone, so no repeat-hit immunity is added. A planet below 0.16 mass still dies to one hit
  by
  the existing minimum-mass rule.
- Comet Rider: with comets respawning after one touch, healing half of the damage gave about +25% mass per comet,
  roughly
  one comet every 10 seconds, which is unbounded growth up to the cap. It now heals 20% of the calculated damage (about
  +10% mass), at most once every 5 seconds (comets touched during the cooldown pass harmlessly), and food gives
  -10%, like Solar Sail and Predator. The unwired "visible glow" downside is dropped.
- Ablative Crust: the mass above the surviving 30% used to vanish, so the attacker got nothing and the perk had no
  cost. It now drops as loot at the planet (the whole lost mass, in the standard loot pieces), so an attacker next to it
  can still pick it up, the perk has the downside every perk needs, and mass is conserved.
- Bots against the player. Kept on purpose: bots are slower (3.0 against 3.6, boost 6.0 against 7.2) because the
  difficulty setting scales reactions, not speed, so a player can always outrun a bot; bots never die from damage (they
  shrink to the minimum mass and can only be eaten); bots have no spawn protection (they respawn at least 30 u from
  players) and take no border penalty (they steer away from the border); a protected player can eat bots but not other
  players, because bots have no protection to respect. Changed: bots grew 1.5 times slower from food (multiplier 0.01
  against 0.015) and had no food magnet, so the player picked food up from about 1.7 times its body radius at the start
  (about 1.4 times at the cap) while bots had to touch it; by the numbers bots stay small and the player becomes the
  permanent leader of a solo run (not yet measured). Medium and Hard bots now use the player's multiplier
  and the same magnet (reach 0.2, 5 u/s, applied every 0.1 s); Easy bots keep the old handicap.
- Boost cost: a flat 0.004 per 0.15 s was 27% of the mass per second at mass 0.1 but 0.3% at mass 8, so "every decision
  costs mass" held only for small planets. The cost per tick is now max(0.004, 0.2% of mass): unchanged below mass 2.0
  and about 1.3% of the mass per second at the cap. The Ion Trail multiplier applies on top, bots use the same rule,
  and 80% still returns as food.
- Tier IV: tiers end at IV by design. Slither.io has no tiers: after mass 1.4 growth is continuous through size, score
  and the leader bounty, and a fifth tier would need new HUD, achievement and mission content without a new mechanic.
- Not changed: the XP weights (1 XP per 2 s of life up to 900 s against 1 XP per 2 score points) favor survival over
  play; revisit them if playtests show idle farming.
- Verification gap: the growth probes disable comets, bots and events (appendix B), so the pace targets in section 4
  must be measured again with them on.

## 6. Mechanics

### Comets: agreed design (November 16, 2026)

- Pool of 30, regular speed 2.5–3.5 u/s, a straight course with no homing and no sharp turns.
- A new pass starts outside the view of living players: at least 55 units from each, with a margin for the camera. If
  there is no safe place, the comet waits for the next attempt off the map. The server picks the position and course.
- The name is always visible regardless of old saved settings; the label is 25% smaller than before. The visibility
  toggle was removed from the settings.
- A blue glowing tapering tail keeps about 1.4 seconds of movement, shows the heading, has no collider and deals no
  damage. It is cleared on respawn or teleport and never joins different places on the map.
- Every 1.5 seconds a comet may leave a small regular pellet behind its body. Trail pellets use a separate
  budget of 90 records per world and stay until collected. Pause stops movement and trail creation.
- An unprotected hit removes 50% of the victim's current mass and current mass score, independent of comet size.
  Existing minimum-mass/death rules apply (mass never drops below the planet's minimum; a hit that would take it
  there defeats the planet); peak score and earned XP are retained. A moon still intercepts the hit; Comet
  Rider restores 20% of the calculated damage instead, at most once per 5 s. This deliberately harsher moving hazard,
  absent in Slither.io,
  makes avoidance meaningful as requested by the user.
  Strengthening the damage is decided separately after playtests.
- Comets cannot be killed (November 20, 2026, at the user's request): no planet can eat or destroy one, the only
  answer is to avoid it. A contact with a planet or an intercepting moon removes the comet from that spot and the
  server respawns it elsewhere by the safe-spawn rule above.
- The meteor shower keeps its 6 s warning, the strip, 12 consecutive passes at about 8 u/s, and 5 loot piles after the
  event; it uses the same tails and the capped food trail.
- Checks: EditMode for safe spawning and the trail budget, PlayMode for movement, respawn, interception, labels and the
  tail at different zooms; host/client and a repeat measurement of the growth pace from section 4. The numbers are
  starting parameters for playtests, not confirmed balance.

Implementation status: permanent labels reduced by 25%, speed 2.5–3.5, safe respawning, blue visual tails and a
capped trail are implemented. The December 1 pass replaced relocation with persistent trail pellets. The earlier
implementation passed 60 selected EditMode tests and 7 PlayMode tests passed,
covering rules, settings UI, movement, respawning, food conservation, damage, moon interception and the meteor shower.
A separate network client, Android performance and the growth-pace measurement from section 4 remain unverified.

### 6.1. Unchanged

Finger control, perpetual motion, food and fields, field migration, golden food, bots with personalities, rooms by code,
2 s spawn protection, continue via rewarded, skins. This is the working base; touch it only based on playtest results.

### 6.2. Tiers (Evolution)

| Tier | Name      | Mass      | Satellites | Perk        | Camera  |
|------|-----------|-----------|------------|-------------|---------|
| I    | Asteroid  | 0.08–0.35 | 0          | none        | close   |
| II   | Planet    | 0.35–0.8  | 2          | pick 1 of 3 | farther |
| III  | Gas giant | 0.8–1.4   | 2          | pick 1 of 3 | farther |
| IV   | Star      | 1.4–8.0   | 2          | pick 1 of 3 | maximum |

Rules:

- A tier-up comes with a flash, haptics and a perk pick screen. The first tier II milestone unlocks two moons. Offers
  show three cards (10 seconds to choose,
  otherwise the first card is applied).
- Dropping below a tier threshold removes the tier, but **perks stay** until the end of the life (otherwise the penalty
  is doubled).
- A new life resets perks; rewarded continue keeps perks and restores the full mass from before the lethal hit at the
  defeat location. Satellites reset on death and form again on
  revival according to the current tier.
- Progressive disclosure: on tier I the player only knows "eat and run"; moons and perks are explained when they appear.
- Tier IV is the last tier: from 1.4 to the cap of 8.0 growth is continuous (size, score, leader bounty), as in
  Slither.io (section 5, November 20 audit).

Current differences: a tier drop has a hysteresis of 0.03 mass (`TierRules`); a perk pick is granted on the first
arrival at each new tier in a life. The server adds a 0.75 s margin to the 10 s pick window. Cards and tutorial are
wired. Death clears satellites; continue rebuilds them for the revived tier. Both behaviors have PlayMode regression
coverage.

### 6.3. Moons (tail replacement)

Satellites orbit the planet and let it hurt a bigger opponent without a size advantage.

| Parameter                              | Value                                                                                                             |
|----------------------------------------|-------------------------------------------------------------------------------------------------------------------|
| Orbit radius                           | 1.7 × body radius (collider radius × scale)                                                                       |
| Angular speed                          | 90°/s, all moons turn the same way, each planet has its own starting phase                                        |
| Moon radius                            | 0.2 × body radius; visual is a shrunken copy of the owner's skin                                                  |
| Damage to another planet on moon touch | max(0.004, 10% of its mass), effectively 10% at mass ≥ 0.04                                                       |
| Knockback                              | 6 u/s, fades in ~0.4 s; the target is immune to any moons for 1.0 s                                               |
| Moon durability                        | 2 hits, then it disappears; regrows in 16 s                                                                       |
| Moon vs moon                           | "ring clash": contacting moons lose one durability; no core damage; both bodies pushed back at 3 u/s, 0.8 s pause |
| Moon vs comet                          | the moon intercepts the comet: the comet respawns, that moon disappears at once, the planet takes no damage       |
| Lost mass                              | 50% of the damage goes to the moon's owner immediately (no food falls on the ground)                              |
| Own moon                               | does not hurt its owner; under spawn protection moons neither hit nor get hit                                     |

Implemented in code:

- Tier II moon unlock (`TierRules`, two moons for the rest of the life), moon state (`MoonLoadout`), geometry and damage
  (`MoonRules`).
- Server logic for strikes, comet interception and ring clashes in `PlanetBody.Moons.cs` (strikes every 0.04 s, rings
  every 0.12 s).
- Moon display `MoonRingView`, threat ring `ThreatRingView`, knockback `PlanetKnockback`, tier-up flash.
- HUD: a Roman-numeral tier and a progress bar to the next tier under the score (`tier-panel` in `Hud.uxml`, the bar
  color depends on the tier).
- Camera: while the player has moons, the scale is at least the outer ring edge × 1.45 (`PlayerCamera._moonViewMargin`);
  on a tier-up the zoom widens smoothly.
- Sound and haptics: tier-up and own-moon strike use dedicated cues (Kenney, CC0) with Success and LightImpact haptics.
- Bots treat enemy moons as a hazard. Eligible Medium/Hard bots also attempt short moon raids against larger
  targets, then retreat after taking damage or exhausting their attack window. They can hunt with moons
  in mind.

Remaining: the first-tier-II hint is a FTUE step, so the translations into 14 languages need checking; bot AI for moons
is deferred.

A moon hit on the captor interrupts an active core capture. The target has a short recovery window to dodge. Destroying
enemy moons with boost is not planned: moons already break on ring clashes.

Implementation: moons are not `NetworkObject`s. Position is computed from server time, the planet position, the moon
index and the slot count; a `NetworkVariable<byte>` mask holds the living moons. A destroyed moon leaves a gap in the
orbit. The server finds contacts with circle queries; hit and ring-clash buffers hold 16 colliders per query.

### 6.4. Gravity

Every planet creates a pull zone for bodies much smaller than itself (mass ≤ 0.6 × its mass).

| Parameter                     | Value                                                                                                       |
|-------------------------------|-------------------------------------------------------------------------------------------------------------|
| Zone radius                   | 3 × planet radius                                                                                           |
| Velocity offset at the center | up to 1.05 u/s (about 29% of the player's speed, 35% of a bot's), falling off quadratically toward the edge |
| Slingshot                     | moving tangentially (60–120° to the radius) for ≥ 0.5 s gives +20% speed for 2 s, then decays               |
| Food                          | magnet: body radius + 0.2 × perk × growth (`FoodMagnetRules`); the gravity zone is not used                 |
| Indication                    | a ring around planets bigger than you: orange, pulsing                                                      |

Implemented: shared `GravityRules`, pull and slingshot in `PlanetGravity`, indication in `ThreatRingView`. The owner
computes it for the player, the server for bots. No separate network messages for pull strength were added.

Decisions: the strength is an absolute offset of up to 1.05 u/s; at speed 3.6 that is about 29%, close to the 35% goal,
so
a fraction of speed is not introduced. Food magnet: body radius + `_foodAttractionRadius` (0.2) × perk multiplier ×
(body radius / 0.28)^0.7 (`FoodMagnetRules`); the gravity zone radius is not used. Bots feel the pull; tactics for
avoiding wells and using the slingshot are deferred.

### 6.5. Perks (starting pool: 9)

| Perk           | Effect                                                                    | Cost                              |
|----------------|---------------------------------------------------------------------------|-----------------------------------|
| Ion trail      | boost speed +15%; damaging trail for 2 s                                  | boost costs 25% more              |
| Magnetosphere  | magnet radius ×1.5                                                        | speed −8%                         |
| Heavy moons    | +1 moon slot, moon damage +50%                                            | speed −5%                         |
| Ablative crust | survives one lethal hit with 30% of pre-hit mass (at least starting mass) | consumed, lost mass drops as loot |
| Solar sail     | speed +12%                                                                | food gives −10%                   |
| Gravity well   | gravity zone ×1.4                                                         | speed −6%                         |
| Nebula veil    | disappear from enemy minimaps for 10 s after a boost                      | 40 s cooldown                     |
| Comet rider    | comets heal 20% of the damage (once per 5 s) instead of hurting           | food −10%                         |
| Predator       | a kill gives +20% absorbed mass                                           | food gives −10%                   |
| Escape Burn    | boost speed +12%, boost turn response 25% shorter                         | boost costs 35% more              |
| Wide Orbit     | moon orbit radius +25%                                                    | orbit speed ?25%                  |
| Surveyor       | marks a dense nearby food sector on the minimap                           | magnet extension ?25%             |

The food penalty applies to wild food. Dropped mass retains its full nutrition. Comet Rider prevents
comet impact damage during its five-second healing cooldown as well.

The pool is a starter set; expand it after playtests. Each perk must have a downside and one strong counter.

Status: twelve perks are available. The server stores an offer of three cards, validates the pick index and applies the
first
card
after 10 s (+0.75 s for network delay). The pick screen is `perk-panel` in `Hud.uxml`, shown by `PerkPresenter`
through `IPerkView` (`SessionHudView`); texts live in `UIStrings.csv` in 14 languages (names and descriptions should be
proofread by native speakers). Bots get no perks.

Offer rules: one pick for each new tier II–IV per life. Losing and regaining a tier gives no offer; jumping several
tiers
queues one pick per tier. Death resets perks and the queue; continue via ads keeps perks.

Balance and implementation differences:

- "Gravity well" lowers movement speed by 6% instead of slowing the moons.
- The crust leaves at least the player's starting mass (currently 0.08, equal to the minimum); when it triggers on a
  drop
  to the minimum mass, the restore is applied on the next frame, because `Capacity` cannot be changed inside its own
  `OnValueChanged`: assigning again after that does not fire the callback. The deferred restore must never lower mass
  already gained from food in the meantime; healing must not trigger another lethal minimum-mass transition.
- The mass the crust removes (everything above the 30% that survives) drops as loot at the planet, so an attacker that
  failed to eat it can pick the mass up.
- "Nebula veil" invisibility shows only as disappearing from the minimap and bots losing the target; there is no
  separate
  effect on the planet.
- "Ion trail" deals 70% of moon damage, and the victim gets the same one-second immunity as from moons.
- The "Comet rider" glow was dropped: its downside is the 10% food penalty, a heal of only 20% of the damage and a 5 s
  cooldown between heals.
- Active perks are shown as badges under the score (color per perk, the letter comes from the localized name); rerolling
  the cards for ads is deferred.

### 6.6. Combat: rule summary

| Contact                     | Result                                                                                                           |
|-----------------------------|------------------------------------------------------------------------------------------------------------------|
| Core ≥ 1.20 × target core   | 0.45 s sustained overlap; immediate growth at most 10% of attacker mass, remaining mass and overflow become loot |
| Core × enemy moon           | damage, knockback, the moon loses durability                                                                     |
| Moon × moon                 | bounce                                                                                                           |
| Planet × comet              | 50% mass damage, then the comet respawns; a moon intercepts it instead                                           |
| Planet × border             | movement blocked at the edge, mass lost on entering the zone, red vignette; no push-back needed                  |
| Planet × black hole (event) | −25% mass, then food is spat out                                                                                 |
| Tier III+ death             | deferred: "supernova", a 6 u shockwave pushes away, loot flies out in a ring over 1 s                            |

The calculations are split among the pure `CombatRules`, `GrowthRules`, `MoonRules`, `GravityRules`, `TierRules` and
`PerkRules`; they have EditMode tests. Contacts and network state changes stay in gameplay classes. The black hole is
implemented as a cosmic event (6.8); the supernova on death is deferred.

### 6.7. Leader and bounty

- The top-1 by mass gets a crown and a beacon: visible on everyone's minimap; a pointer arrow is deferred.
- Killing the leader gives +25% absorbed mass.
- A lever against snowballing: "burnout": above mass 1.2, a passive loss of 0.2 × (mass − 1.2) per minute unless food
  was picked up in the last 3 s.

Current implementation: the leader is chosen among players and bots with mass from 0.4; on equal mass the smaller
`NetworkObjectId` wins; recomputed every 0.5 s. There is a ring, a minimap highlight and an absorption multiplier of
1.25. There is no pointer to the leader (deferred); "burnout" is enabled only if playtests show a snowball for the
leader. The existing arrow shows the player's own movement direction.

### 6.8. Cosmic events

Phase 4 status: events, the map and the daily modifier are implemented in code. The event schedule is not sent
over
the network: every participant computes it from the day number (UTC) and server time (`CosmicEventRules`), only the
server applies effects, everyone draws the visuals (`WorldDirector` owns the rules, `WorldFeatureView` the visuals). One
event every 90–150 s, a banner 6 s before
the
start, and a minimap marker for the whole event. Types come in triples (each once in random order), so there are never
two identical events in a row.

| Event         | What happens                                    | Reward/risk                                                       |
|---------------|-------------------------------------------------|-------------------------------------------------------------------|
| Meteor shower | 12 comets cross a strip of the map (25 s)       | 5 loot piles along the strip afterward                            |
| Supernova     | a star pulsates for 30 s, then explodes         | 4 big loot piles in a ring                                        |
| Black hole    | moves for 40 s, pulls planets and absorbs food entering its core | −25% mass once per event, four loot piles outside the former core |
| Solar flare   | dropped from the plan: three types are enough   | —                                                                 |

The daily modifier (`DailyModifierRules`) is chosen by day: weak gravity ×0.5, strong ×1.5, gold rush (event loot ×2)
or
none; a banner shows at the 8th second of play. Gravity scales as a whole (planets, stars, the black hole), not only for
events; we keep that. The host publishes the day number once, when the world becomes ready
(`NetworkWorldReadyState.WorldDay`, a server-written network variable). Every peer builds its map, modifier, loot scale
and event schedule from that number, so a device clock that is wrong or a midnight that passes during a session cannot
make participants disagree. Slither.io has no such feature; the rule follows its server-authoritative world state.
The online protocol version is `planet-io/9` because older peers derive the day from their own clock.

### 6.9. Map

- Now: 440 × 296, 1 home field and 16 migrating ones.
- Phase 4: 4 neutral stars (static gravity wells for the slingshot, strength 0.8, zone 14), a pair of wormholes (the
  teleport exits 5 u from the other entrance, 10 s cooldown per planet), 3 nebulae (a planet inside disappears from the
  minimap and from bots' view). Positions come from `MapFeatureRules` by day number, outside 40 u from the center, stars
  no closer than 90 u.
- Respawn: the server scores 8 random candidates (`Player.Respawn`): score = food within radius 12 (up to 40 items) /
  40 +
  2 × min(1, distance to the edge of the nearest body that can eat the player / 22). Food and planets come from
  the live arena state. Rewarded continue revives at the defeat location with five seconds of protection. The full mass
  and perk reward preserves the run the player chose to continue.

## 7. Progression and meta

Phase 3 status: rank, stardust, missions, streak, the results screen, buying skins with stardust, a step-by-step FTUE
and
local analytics are implemented. The rank reward is done: stardust `5 + rank` for each new rank (about 600 across all 30
ranks, less than half the price of the eight paid skins); it counts toward the run's stardust and toward "Double
stardust". Deferred: moon sets, trails and explosion effects (need art and a shop screen) and server-side leaderboard
storage. Google Play Games sign-in, cloud save, leaderboards and achievements are implemented after release (section
7.2).

| System                        | Description                                                                                                                                                                                |
|-------------------------------|--------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| Rank                          | XP per run: lifetime, peak mass, kills, tier. 30 ranks, reward: stardust 5 + rank                                                                                                          |
| Stardust                      | soft currency per run, spent on cosmetics; rewarded gives ×2                                                                                                                               |
| Cosmetics                     | planet skins (exist, 12 of them, 4 free); moon sets, trail, explosion, nickname frame come after release                                                                                   |
| Missions                      | 3 a day ("eat 3 planets", "reach tier III", "survive 4 min"), with UTC rollover before run credit. A completed rewarded ad grants one eligible swap for the day on which it was requested. |
| Streak                        | daily login: growing reward, reset on a missed day                                                                                                                                         |
| Achievements and leaderboards | Google Play Games: peak mass, kills per run, total kills; 10 achievements (section 7.2)                                                                                                    |
| Cloud save                    | Google Play Games saved game: progression, profile, skins; highest XP wins on conflict (section 7.2)                                                                                       |
| Results screen                | killer and their tier, peak mass, time, XP with an animated rank bar, "Play again" and "Continue" buttons                                                                                  |

### 7.1. How it works in code

| Part           | Where                                             | Rules                                                                                                                                                                       |
|----------------|---------------------------------------------------|-----------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| XP and rank    | `XpRules`                                         | XP per run: 1 per 2 s of life (up to 900 s), 1 per 2 points of peak mass, 25 per kill, 20 per tier above the first; 30 ranks, step 100 + 40 × (rank − 1)                    |
| Stardust       | `DustRules`                                       | a quarter of the XP earned (minimum 1); ads double the run's stardust; a skin costs 250                                                                                     |
| Streak         | `ProgressionState.RefreshDay`                     | logging in on a consecutive day gives 10 stardust, plus 5 for each further day, max 50; a missed day resets to 1                                                            |
| Missions       | `MissionRules`                                    | 3 a day from 7 templates, chosen deterministically by day number; one reroll a day, only for an untouched mission                                                           |
| Run accounting | `ProgressionState.ApplyRun`                       | each run has a unique `RunId` (UTC ticks), so "continue" and a repeated death pay only the difference                                                                       |
| Storage        | `ProgressionService`                              | `player-progress` slot in `SaveStore`; the "day" is counted by UTC on the device clock                                                                                      |
| Run statistics | `RunResultService`                                | lifetime, peak mass and tier, kills, perks, killer                                                                                                                          |
| Results        | `DefeatPresenter` + `IRunResultView`              | time, kills, tier, killer, an animated rank bar, reward, a "Double stardust" ad button                                                                                      |
| Menu           | `ProgressMenuPresenter` + `MainMenuView.Progress` | the missions screen and a "!" badge on the button when a reward is ready; the app version is shown at the bottom of the main menu and progression rank stays on run results |
| FTUE           | `GameplayTutorialPresenter`                       | encounter-driven lessons in Play with Bots; each acknowledgment is saved, and the arena pauses while a lesson is open                                                       |
| Analytics      | `LocalAnalyticsService`                           | events from Appendix A go to the debug build log; there is no external backend                                                                                              |

Application startup uses `RD.Startup` to load persistent state before initializing content and entering the menu.
String-table loading and locale changes use the shared Unity Localization provider. Planet_IO supplies its table and
font
fallback. UI safe-area containers and modals use the shared Foundation inset calculation.

Saving goes through `RD.Save`, day and streak timers through `RD.Timers`, haptic feedback through `RD.Haptics`, settings
through `RD.Settings`. Do not write new equivalents in the project; extend shared modules in the linked `UnityTemplates`
checkout (see the README).

### 7.2. Platform services (after release)

Platform services sit behind contracts in `Runtime/Core/Contracts/Services`; the rules are pure classes in
`Runtime/Core/Services` with EditMode tests. Google Play Games is unavailable in the Editor; device sign-in
requires IDs from Play Console. Android release validation automatically lists missing
Play Games IDs as a warning during the AAB build. Two icon buttons (leaderboards,
achievements) sit in the top corners of the main menu and show only while signed in; sign-in lives in Settings.

Monetization decision (November 17, 2026): only player-requested rewarded ads are supported. There are no
interstitial ads, purchases, ad-removal entitlements, or restore-purchase controls. This departs from ad-supported
.io restart flows to keep every ad optional; continuing, doubling stardust, and ad-gated cosmetics still require
the rewarded ad to grant its reward.

| Service                | Where                                             | Rules                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                     |
|------------------------|---------------------------------------------------|-----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| In-App Review          | `PlayReviewService`, `ReviewPromptRules`          | Right after a rank-up on the results screen; at least 5 finished runs and 2 days since the first run; at most 3 prompts in a lifetime, at least 90 days apart. The Play quota can still hide the dialog: that is not an error                                                                                                                                                                                                                                                                                                                                                                                                                                                                             |
| Sign-in and cloud save | `PlayGamesService`, `CloudSaveRules`, `CloudSync` | Silent sign-in at start; a "Sign in" button in the menu if it failed or was cancelled. After sign-in the snapshot `planetio-progress` is merged with the local data: the side with more XP wins the progression, skins are unioned, best score and total kills take the maximum. Check for an upload after each run (at most once per 60 s) and flush pending profile, progression and service changes on pause. Each write merges with the latest snapshot before committing, and concurrent Play Games versions use the same merge rules. Dust earned on the losing side is lost: there is no spend ledger to merge, and a 5–10% loss on the rare two-device case is cheaper than a duplicated currency |
| Leaderboards           | `PlayGamesService`, `ScoreValidationRules`        | Three boards: peak mass in a run, kills in a run, total kills. A run is reported only if it passes the plausibility check (duration at least 10 s, mass within the physical maximum, kills no faster than one per 2 s plus 3) and the run never used Easy, because Easy lowers incoming damage                                                                                                                                                                                                                                                                                                                                                                                                            |
| Achievements           | `AchievementRules`                                | 10 achievements: tier II, III, IV; 5 and 15 kills in a run; survive 5 minutes; rank 5, 15, 30; a 7-day streak. Unlocked ones are cached locally and in the cloud save, so they are reported once                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                          |

Cloud sync republishes qualified peak mass and total kills on first sync, after a cloud merge
changes local data, and when the local ranked records are ahead of the cloud snapshot. Personal
records remain separate from these ranked records.

Anti-cheat decision. Global lists accept client-reported numbers: Play Games validates nothing. The movement is
owner-authoritative and the host is a player's device, so there is no trusted process that could
validate speed, bounds or teleports, and Play Integrity needs a server to verify its token. The plausibility check
above only stops accidental and crude cheating. Real protection needs a backend (Cloud Code or a small function that
verifies a Play Integrity token and signs scores) and stays deferred; a spoiled leaderboard can be reset in Play
Console.

## 8. Modes

The CrazyGames WebGL build starts the bot arena through NGO's Single Player Transport, which runs in
the browser without network sockets. Private rooms are available in the Android build. The WebGL
build embeds the English UI string table as a player resource and retains sound effects. It ships
without music or third-party ads for Basic Launch. The WebGL menu offers Play and Settings and hides
Online. Desktop browsers steer with the mouse, WASD or the arrow keys and hold Space to boost.
A dismissible controls card appears for up to eight seconds of active play. The Controls section in
Settings can be expanded and collapsed from both the menu and the arena.
The joystick, touch boost button and touch layout settings are hidden on desktop WebGL.
Mobile browsers and Android use the existing touch controls. The page keeps keyboard input when
the game canvas is out of focus.
The canvas fills the CrazyGames iframe. CrazyGames provides the fullscreen control.
WebGL starts on the Ultra quality level so the arena renders at the canvas resolution.
The Gameplay sprite atlas uses uncompressed RGBA32 on WebGL to preserve the planet gradients
and silhouettes. The sprite atlases keep their Android overrides.

December 10, 2026 browser verification on the December 6 WebGL build: Edge at a 960 x 600 canvas on
an RTX 5070 Ti loaded the arena, reached the defeat screen, restarted through Play Again, and restored
the best score after a page reload. The Brotli build is 26.72 MB. Over 12 seconds of active play,
Unity reported a mean of 61 FPS and 258.64 MiB of used Wasm heap with 301.69 MiB allocated.

| Mode                       | Status      |
|----------------------------|-------------|
| Classic arena (endless)    | exists      |
| Single player against bots | exists      |
| Private room by code       | exists      |
| Daily modifier             | exists      |
| "Solar system" teams       | not planned |

## 9. Monetization

Principle: all ads are rewarded and shown only at the player's request. There are no purchases or automatic ad
placements.

| Placement               | Type     | Status        |
|-------------------------|----------|---------------|
| Continue after death    | rewarded | exists        |
| Skin for watching       | rewarded | exists        |
| Stardust ×2             | rewarded | exists        |
| Mission reroll          | rewarded | exists        |
| Reroll the 3 perk cards | rewarded | after release |

Only player-requested rewarded ads are supported. Ad consent (UMP) is already implemented through `IAdPrivacyService`.

## 10. Android UX

- Edge-to-edge: the game background fills the whole screen, including the area under system bars and cutouts; buttons
  and important HUD stay inside `Screen.safeArea`. System bars are hidden, appear briefly on swipe and have a
  transparent
  background. The release Android build uses R8 (Minify Release); the build script sets and verifies these settings. On
  a
  device, check both landscape rotations, gesture and three-button navigation, and returning from ads and the consent
  form. This is a platform adaptation of the interface; the .io mechanics do not change.
- Controls: a floating joystick by default, or a fixed one in the bottom corner of the chosen side (a toggle in
  settings, see section 5), and a boost button for the second finger. In-interface hints describe touches, not keys.
- **Threat ring**: the planet outline is red if it is bigger than you, green if smaller, neutral if equal. The meaning
  is
  also coded by shape, without a setting: a dangerous planet has a thick pulsing ring, the others a thin one.
- HUD: a mass bar with tier ticks, perk badges, a kill feed, a small movement arrow at the planet edge, and a minimap
  with the leader beacon, an event banner.
- Main menu: three actions on screen (profile, Play, Online) and two corner icons (missions,
  settings). Everything else opens in separate windows, as in Slither.io, where the main screen has only a nickname,
  Play and a skin picker. Keep progression rank off the main menu; show rank progress on the run-results screen instead.
  Show the application version discreetly at the bottom of the main menu.
- In Play with Bots, show one tutorial lesson at a time as its encounter or milestone appears. The player
  resumes play by acknowledging the lesson and can skip the remaining lessons. The existing
  `onboarding.tutorial-completed` key suppresses all lessons for returning players. These lessons appear only in Play
  with Bots.
- Haptics: moon hit, kill, tier-up, death.
- Every new screen is built on UI Toolkit (UXML/USS in `Assets/_Project/UI`), localized through `UIStrings.csv`. For 14
  languages write as little text as possible: icons and numbers instead of phrases, no more than 20 new strings per
  phase.

## 11. Art and audio

December 13, 2026: add “Cipher” by Kevin MacLeod to the arena rotation after the gameplay theme. Publish its CC BY 4.0
attribution and license URL in Settings under Music Credits. WebGL plays the gameplay theme and Cipher in the arena and
keeps the menu silent; native builds retain the full music rotation. Cipher uses the Fast Follow audio group. Use
compressed audio for the two WebGL tracks.

December 1, 2026: add the CC0 tracks "Space Echo" and "Outer Space Loop" to the in-match rotation.
Use streaming imports in the local `PlanetIO_Audio_FastFollow` Addressables group, with the existing music volume and fades.
The game playlist advances at the end of each track. See [audio credits](../Assets/_Project/Audio/AUDIO_CREDITS.md).

Android Play Asset Delivery (December 10, 2026): use the official Addressables for Android package and publish one
Android App Bundle. Deliver Boot, MainMenu and Game with the app at install time. The host loads Game through
NGO's `NetworkSceneManager`, which requires the scene to remain in Build Settings. Keep all
localization tables and the menu/game fallback tracks in Install Time content. Initialize Android localization
asynchronously before building the application scope, because the Play Asset Delivery provider requires asynchronous
loads. The five extra music tracks share one Fast Follow group. Startup and gameplay proceed while those tracks
download. The existing `preload` label must not include Fast Follow content. Use no On Demand pack until genuinely optional maps,
modes or cosmetics exist. Enable Split Application Binary for AAB builds as required by Unity's PAD integration;
build local APKs without it so Addressables content stays in StreamingAssets and no OBB is produced. The current
project has no Addressable gameplay scenes, models or textures, so the first size reduction is limited to optional
music. Moving Game content into PAD requires a separately designed and tested NGO-compatible scene transition; do
not also include those assets in Addressables while they remain direct scene dependencies.
[Addressables for Android](https://docs.unity3d.com/Packages/com.unity.addressables.android@1.1/manual/index.html)

Audio mix and variety (November 17, 2026): keep music at a maximum source gain of 0.45 and
apply a 0.2 global SFX gain before cue volumes (currently at most 0.7). Measured source
levels put the loudest cue about 3 dB below the gameplay theme at equal slider settings.
Raise the two new tracks to approximately -20 dB mean level to match the existing gameplay theme.
Keep both sliders independent. Add two free CC0 ambient
tracks, "Exploration Theme" by Cleyton Kauffman and "Steller Dreams" by Synth-thetic, alongside
the existing themes. Randomize the track on entering the menu or a game; remember each pool's
last choice across launches and exclude it from the next selection. Keep looping, streaming,
Addressables delivery and the existing fades. Record sources in `Assets/_Project/Audio/AUDIO_CREDITS.md`.

Settings audit (November 17, 2026): the existing music and effects sliders independently mute
their category at zero and persist through `RD.Settings`. Apply effects changes to active boost
loops immediately, including loops started while muted. The linked Unity Templates `RD.Haptics`
module is already used for damage, moon strikes, kills, tier-up, slingshots, perk picks, mission
rewards and death; the persisted haptics toggle controls all these calls.

- Moons: reuse small-planet sprites from `Sprites/Planets`, one material, a `SpriteRenderer` pool.
- Effects: tier-up (flash + ring), moon hit (sparks in the strike direction), supernova (shockwave), boost trail.
- Audio goes through the existing `SfxCatalog` (Eat, Hit, Kill, Death, Boost, plus MoonHit, TierUp and EventWarning from
  Kenney, CC0); the bounty cue is deferred. Music is already delivered through Addressables.
- Store screenshots: a series of English UIs, different skins and nicknames, the middle of a run near bots and comets,
  three size sets (following the project memory rules).

## 12. Technical plan

### Project folders

- Keep first-party assets under `Assets/_Project`. Store world graphics in `Art/World`,
  interface graphics in `Art/UI`, atlases in `Art/Atlases`, and effect materials in `Art/VFX`.
- Group UXML and USS by screen under `UI`, with common styles and panel settings in `UI/Shared`.
  Put actor prefabs in `Prefabs/Actors`, group configuration by purpose under `Settings`, and
  organize audio into `Audio/Music`, `Audio/SFX`, and `Audio/Cues`.
- Group runtime scripts by feature within their existing assemblies. Organize editor scripts by
  workflow and tests by feature within the existing EditMode and PlayMode assemblies.
- Move assets with their `.meta` files. Update literal paths in UI Toolkit assets, editor tooling,
  and tests, and preserve atlas membership and Addressables keys.

### Runtime organization

- Keep the existing runtime assemblies. Reference direction: Core has no project references, Gameplay uses Core,
  Application and Infrastructure use Core and Gameplay, UI uses Core, Application and Gameplay, and Bootstrap
  composes all of them. `RuntimeSourceRulesTests` guards Core from Netcode, VContainer, scenes and Unity Services, and
  allows scene-wide object lookups only inside `NetworkObjectDependencyInjector`.
- Identify a network session attempt by an attempt id and a cancellation token. A result that arrives after
  its attempt was cancelled leaves its own session instead of adopting it. Teardown is bounded by timeouts and always
  ends in `Offline` or `Failed`, never in `ShuttingDown`. See `docs/Networking.md` and `docs/Lifecycle.md`.
- Keep pools creation-only. The spawner takes an inactive object, sets its state, then activates and spawns it.
  Systems that need the live comets read `ObjectPool<Comet>.Created`.
- Keep the moon ring geometry (nearest moon in range, moon-against-moon clash search) in Core (`MoonRing`,
  `MoonGeometry`) with EditMode tests. `PlanetBody.Moons` decides when to look and what a hit does, and keeps the
  network variables and the impact RPC.
- Keep session attempt bookkeeping (`SessionAttempts`) and the Continue, Play Again and Double Dust state
  (`RunRevivalGate`) in Core with EditMode tests. `NetworkSessionService` and `RunResultService` own the wiring.
- Keep the queue of food piles waiting for a free drop slot (`PendingPiles`) in Core with EditMode tests. `FoodSpawner`
  publishes them, and `LootDrop` takes back the loot a defeated player dropped when that player continues the run.
- Keep bot boost and dash timing in plain helpers (`EnemyBoost`, `EnemyDash`) owned by `EnemyMovement`. The serialized
  tuning fields stay on the component.
- Split `WorldDirector` (rules, server effects, timing) from `WorldFeatureView` (stars, nebulae, wormholes and the
  black hole visual). The director builds the map once the host publishes the world day and never needs a visual root.
- Group core rules by feature and use the world bounds type as
  the source of truth for arena geometry. Keep bot decision rules in Core.
- Group application services by match, progression, and profile. Keep network player spawning with match orchestration.
- Use GameplayTutorialPresenter for tutorial orchestration and SessionHudView.Tutorial for the
  tutorial overlay bindings. Use PlanetBody for the shared networked base of players and bots.
- Keep the defeat panel bindings, button subscriptions, and rank animation together in `SessionHudView.Defeat`.
- Keep perk card bindings, click subscriptions, and the offer timer display in `SessionHudView.Perks`.
- Apply rewards and report completed runs in the application layer. The defeat UI presents the resulting reward.
- Preserve script asset GUIDs, serialized fields, network behavior ordering, and gameplay tuning.
- Drive match scene transitions from the network session service. The host loads Game directly through NGO
  in solo and online matches. The menu shows localized session loading progress until Game takes over.
  NGO load completion for Game, or a guest finishing synchronization with Game active, sets the network
  session to `InGame`. `GameFlowService` enters `Playing` and hides the arena overlay when the session is
  listening, the shared world marker and local food view are ready, and a player is connected.
  For guests, the food view requires the initial snapshot and the local client must be connected.
  Android Back cancels the scene transition through the normal return-to-menu path.
  The arena keeps its two-press exit behavior.
  Reject an overlapping start request without changing the active session's state or failure status.
  `MatchWorldInitializer` owns the host's spawner setup, spawn batches and world-ready publication.
  `GameFlowService` owns arena readiness and the transition into gameplay.
  Load rejection, world initialization failure, and guest readiness timeout return the player to the menu.
  Bump the online protocol version when removing the Loading scene to reject peers with the old scene flow.
- Complete defeated runs in the application layer, including score, rewards, and ad eligibility.
  The defeat presenter renders the result and forwards player actions. The same match-scoped service
  tracks run statistics. Continue resumes the same run, and Play Again starts a new one after
  the server confirms the respawn. Record the attacker's tier when attributing the defeat.
  Track Continue and Play Again as mutually exclusive pending revive actions. Track Double Dust separately.
  Continue and Double Dust apply ad rewards only while the defeat result that opened the ad is current.
  Double Dust adds the earned dust again and leaves the run result open.
- Bind score, direction arrow, and perks to the local player through a single HUD presenter.
- Keep one arena directory in the game scope and resolve the local player from its network manager.
  Arena readers filter the directory for the actors they need.
- Give food replication the authoritative table directly. Rendering and read-only queries use the
  host table or the guest replica for the local peer.
- Choose bot intent in Core, including the priority of starting, maintaining, and ending a moon raid.
  `EnemyMovement.Think` gets arena observations from `EnemyAwareness`, passes them to `EnemyDecisionRules`,
  and applies the chosen intent.
- Use one pending-write lifecycle for profile, progression, and platform state in
  `Application/Persistence`. Retain the existing save slots and data formats.
- Spawn the server world before announcing readiness. Keep each perk card's UI bindings together, and make the
  bot's threat priority explicit at the point of selection.

Editor workflow (November 17, 2026): keep only `Build release AAB` and `Set signing password` in the
`Planet IO > Android` menu. Release settings, icons, validation and Android version codes are handled automatically
by the build command; before every player build, increment the patch component of the app version shown in the menu.
Remove the other project menu shortcuts while retaining their callable editor methods.
After validation succeeds, the AAB command clears `Builds/Android`, including old bundles, symbols and
backup folders, before writing the new build. Other build directories are preserved.

1. **Rules in pure classes with tests.** `CombatRules`, `TierRules`, `GravityRules`, `PerkRules`, `XpRules` modeled on
   `GrowthRules`; tests in `Tests/EditMode`.
2. **Shared combat code.** Done in phase 0: the eating threshold and absorption share moved into `CombatRules`;
   `_eatSizeRatio` and `_initialCapacity` were lifted into `PlanetBody` (same field names, so prefabs do not change);
   `Player` and `Enemy` call `CanDevour`. A single `OnTriggerEnter2D` was not made: tests call it through reflection on
   `Player`, and the protection rules differ for player and bot.
3. **Split `Player.cs`.** Done as `partial`: the main file, `Boost`, `Border`, `Combat`, `Lifecycle`, `Appearance`,
   `Perks`, `Abilities`, `Respawn`. Keep serialized fields and RPCs. Extract separate components only when needed;
   adding a
   mechanic does not require a new architecture.
4. **Bots as the same planet object with an AI controller.** Moons and gravity are shared through `PlanetBody`; perks
   still belong to `Player`. Deeper AI (keeping moons toward the enemy, avoiding the pull zone, using the slingshot) is
   deferred; perks for bots are not planned.
5. **Network fields:** `NetworkVariable<byte>` for the tier and the moon mask, `NetworkVariable<ushort>` for perks, and
   the leader and stealth flags are implemented. The server stores the offer, and `ChoosePerkRpc(index)` validates the
   index. Widen the perk mask only if the current range runs out.
6. **Events:** the server-side `CosmicEventDirector`; the event state is a `NetworkVariable`; the banner is in the HUD.
7. **Food and network.** Replace individual food network objects with server-owned records, a spatial index,
   binary snapshots and batched change messages; render food only on graphical clients (including the host).
   Keep the full 2000 ambient records on clients initially; local visibility culling does not need network
   subscriptions. Add region subscriptions only if measured traffic requires them. See section 5 for the food
   wire protocol. Compare the data-only implementation with the
   former object baseline on the same device. The phase 5 target remains 55 FPS.
   Performance pass (November 16, 2026, from a code read, not yet measured on a device): the HUD reads
   `PlanetDirectory` instead of scanning every spawned `NetworkObject`; the minimap refreshes at 10 Hz and writes only
   changed styles; dropped food formerly used one heap-based expiry queue (removed in the December 1 pass);
   the eat-effect RPC goes only to clients whose player is within `EatEffectRules` range; moon, threat and
   nameplate views skip planets outside the camera rectangle (`ViewBounds`); weak devices (`DeviceTierRules`) start on
   the Low quality level (no HDR, render scale 0.85); `NetworkRigidbody2D` is removed
   from the food prefab. Deliberately not done, reasons recorded in section 15: distance-based food visibility and
   ambient food as data (both were deferred then; the data-only replacement is now implemented), tick alignment
   (tunneling
   at boost speed), a higher
   `NetworkTransform` threshold (bodies always move, so it saves nothing).
   Performance follow-up (November 17, 2026): keep the 60 FPS gameplay target, but cap mobile menu/loading
   scenes at 30 FPS to reduce idle power use. Use Sprite Atlas V2 with built-in delivery and a prebuild
   updater: Gameplay contains planets/comets and food; Controls contains button sprites, including future
   additions. Keep full-screen backgrounds, the repeating grid, UI Toolkit vector icons and the edge vignette
   outside gameplay atlases. Use rectangular packing for Controls to preserve UI sampling. Set the Universal
   Renderer intermediate texture mode to Auto, allowing URP to allocate it only when required by post-processing
   or scaling. Preserve HDR/bloom on the standard profile pending device profiling. Cull the separate moon
   root when its planet leaves the view, so stale moon transforms cannot remain visible or render unnecessarily.
   These changes do not alter growth, food quantity, movement, zoom or magnet rules. Device heat reduction
   and sustained frame times remain unmeasured; do not infer a device speedup from Editor results.
   Visual quality follow-up: use FXAA on the game and menu cameras. Use trilinear mipmaps on the
   Gameplay and Controls atlases, repeating grid and world rings for scaled views. Keep Controls atlas textures
   lossless on Android to preserve thin alpha edges. Use antialiased circular artwork for the two
   touch controls, keeping their dimensions and active colors.
8. **Anti-cheat before leaderboards.** Server-side validation of speed, bounds and teleports of the owner-authoritative
   transform. Deferred together with global leaderboards (phase 8).
9. **Analytics:** `run_start`, `run_end{cause, tier, mass_peak, duration, killer_tier}`, `perk_offered/picked`,
   `ad_offered/accepted`, `tutorial_step`, `mission_complete`. There is no external SDK: D1/D7 and crash-free come from
   Google Play Console, funnels from the `LocalAnalyticsService` debug log.
10. **Tests:** EditMode for rules, PlayMode for moon hits, tier-up and perk picks with synchronization checks.

## 13. Plan: remove, add, rework

### Remove

| What                                                                              | Why                                                                         |
|-----------------------------------------------------------------------------------|-----------------------------------------------------------------------------|
| Duplicated combat logic in `Player` and `Enemy`                                   | Every new mechanic is written twice and balance drifts apart                |
| The `ShowCometNames` setting and its toggle                                       | Comet names are always shown, in a smaller font                             |
| Random respawn anywhere on the map (`WorldBounds.RandomPosition` in `TeleportTo`) | The player appears in the desert; replace with smart respawn (see "Rework") |
| Dead README links to `Docs/Food-GDD.md` and `Docs/Template-Sources.md`            | The documents were removed in a6a0037; links fixed in phase 0               |
| "Score = mass × 100" as the only metric                                           | Replaced by XP and rank; the number stays only as peak mass in the results  |

Status on November 16: duplicated combat logic, dead links and the single "score" metric are gone; random respawn was
replaced in phase 6; comet names stay and are always shown, only the visibility setting is removed.

### Add

| What                                                               | Phase                             |
|--------------------------------------------------------------------|-----------------------------------|
| Tiers, moons, combat rules `CombatRules`                           | 1                                 |
| Threat ring (size readability)                                     | 1                                 |
| Camera and HUD for tiers                                           | 1                                 |
| Gravity and slingshot                                              | 2                                 |
| Perks and the pick screen                                          | 2                                 |
| Leader beacon, bounty                                              | 2                                 |
| Results screen, rank, stardust                                     | 3                                 |
| Cosmetics: moons, trail, explosion                                 | after release                     |
| Daily missions and streak                                          | 3                                 |
| 60 s FTUE                                                          | 3                                 |
| Google Play Games: sign-in, cloud save, leaderboards, achievements | after release, done in code (7.2) |
| In-App Review                                                      | after release, done in code (7.2) |
| Cosmic events                                                      | 4                                 |
| Daily modifier                                                     | 4                                 |
| Neutral stars, wormholes, nebulae                                  | 4                                 |
| Analytics                                                          | 0 (event schema), 3 (funnels)     |

### Rework

| What                           | How                                                                                                             |
|--------------------------------|-----------------------------------------------------------------------------------------------------------------|
| `Player.cs` (643 lines)        | Done (`partial`), see 12.3                                                                                      |
| `Enemy`                        | Done: a bot is a planet plus an AI controller with a shared combat component, see 12.4                          |
| Border                         | Done: red vignette, blocking at the edge, 8% loss; the push-back is cancelled                                   |
| Comets                         | Telegraphed in advance, intercepted by moons, part of events                                                    |
| Boost                          | Cost max(0.004, 0.2% of mass) per tick, add a cosmetic trail; the Ion trail perk makes it a weapon              |
| Respawn                        | Done: near food and away from bodies bigger than you (`RespawnRules`)                                           |
| Food over the network          | Phase 5: baseline 2000 items, then server records, spatial queries and binary delta replication                 |
| Death screen                   | Exists: killer and their tier, rank progress, "Play again" more prominent than "Continue"; perk reroll deferred |
| Movement (owner-authoritative) | Server validation after release, together with global leaderboards                                              |
| Camera                         | Done: smooth power-law zoom by mass (as in Slither.io) with look-ahead; tiers only set a minimum view for moons |

## 14. Roadmap

Estimates are for one developer, in weeks of active work. Phases 0–4 are implemented in code; the remaining phases
lead
to
the update release and are ordered by the rules in section 2.1.

| Phase                                                | Duration | Content                                                                                                                                                                                                     | Exit criteria                                                                                                                                                            |
|------------------------------------------------------|----------|-------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|--------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| 0–4. Foundation, moons, gravity, perks, meta, events | done     | Sections 6–8; rank, stardust, missions, streak, FTUE, events, map features                                                                                                                                  | Code implemented; on-device verification not finished (the 13 Nov report has scenarios marked Not Run)                                                                   |
| 5. Stabilization                                     | 1        | Full PlayMode without failures, moon-reset regressions, host/client on two devices, FPS and traffic measurement on a weak Android with 2000 food                                                            | All tests green; ≥ 55 FPS on a weak Android; validate data-only food replication (12.7)                                                                                  |
| 6. First minute and feel                             | 1–2      | Done in code: smart respawn, perk badges, rank reward, threat ring shape, small movement arrow, menu split into windows, three sounds. Left: on-device tuning of camera, speed, food, magnet and boost cost | A series of playtests (≥ 5 people): growth pace from section 4 within ±25%; ≥ 80% finish the FTUE; on tier II testers kill a tier III planet in at least 1 of 5 attempts |
| 7. Update release                                    | 1        | AAB build, device smoke test, closed testing, store listing and screenshots                                                                                                                                 | crash-free ≥ 99.5% in closed testing; D1 ≥ 35% from Play Console after release                                                                                           |
| 8. After release                                     | by data  | Done in code: Play Games (sign-in, cloud save, leaderboards, achievements), In-App Review. Left: anti-cheat backend, cosmetics and a shop, rerolls for rewarded, deeper bot AI                              | By retention and rewarded monetization metrics                                                                                                                           |

If time is short, cut in this order: first the sounds, then the rank reward, then the perk badges. Do not cut
stabilization, smart respawn and on-device tuning: without them the update ships with unverified feel and a risk to the
first minute.

## 15. Metrics and risks

Target hypotheses (not guarantees; recheck against test data):

| Metric                | Target                |
|-----------------------|-----------------------|
| D1 / D7               | 35–40% / 8–12%        |
| Session length        | 7–10 min, 4+ runs     |
| Rewarded acceptance   | ≥ 25% of shown offers |
| Crash-free            | ≥ 99.5%               |
| FPS on a weak Android | ≥ 55                  |

| Risk                                    | Mitigation                                                                                                                                                                                                                                                                                                                                                                                                                           |
|-----------------------------------------|--------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| Too many mechanics for a 5-second pitch | Disclosure by tier, FTUE, threat ring                                                                                                                                                                                                                                                                                                                                                                                                |
| Network load                            | Moons are computed analytically, perks sit in a bit mask, events are one `NetworkVariable`; food uses 2000 table records and binary delta replication; online rooms retain periodic recovery checkpoints                                                                                                                                                                                                                             |
| Food replication                        | Data-only food replication is implemented (section 5): magnet, bot, respawn, comet trails use the table; food colliders and NGO prefabs are removed. Editor tests cover two clients and late join; on-device multiplayer measurement remains open. Aligning the 30 Hz network tick with 50 Hz physics risks tunneling at boost speed (9.6 u/s); a larger `NetworkTransform` threshold saves nothing because bodies never stand still |
| Leader snowball                         | Bounty, burnout above 1.2 if needed                                                                                                                                                                                                                                                                                                                                                                                                  |
| Perk imbalance                          | A pick-rate table in analytics, a downside on every perk, all numbers in a `ScriptableObject`                                                                                                                                                                                                                                                                                                                                        |
| Localization cost                       | Icons and numbers instead of phrases, ≤ 20 strings per phase                                                                                                                                                                                                                                                                                                                                                                         |
| Cheating                                | Global lists accept client-reported numbers after a plausibility check only; a trusted backend is the real fix (section 7.2). Lists can be reset in Play Console                                                                                                                                                                                                                                                                     |
| Cloud save overwrites progress          | The side with more XP wins, skins are unioned; the merge is a pure function with tests; the local file is never deleted by a sync                                                                                                                                                                                                                                                                                                    |
| Low player count                        | Bots fill an empty room, the mode does not depend on the number of humans                                                                                                                                                                                                                                                                                                                                                            |

## 16. Assumptions and open questions

The plan for phases 5–8 is built on the assumptions below; confirm or replace them:

1. The audience is casual: short runs, 9 perks, gravity without manual tuning. We do not deepen the system.
2. Single player with bots comes first; rooms by code are an extra mode, so anti-cheat and matchmaking are
   deferred.
3. The time to the update release is 3–4 weeks of active work (phases 5–7).

## Appendix A. Analytics schema

Event names use snake_case, parameters are flat, values are only numbers and short strings. Do not include player IDs or
nicknames in events.

| Event              | Parameters                                                                                                  | When                         |
|--------------------|-------------------------------------------------------------------------------------------------------------|------------------------------|
| `session_start`    | `mode` (solo, quick, room), `bots` (count)                                                                  | entering the arena           |
| `run_start`        | `run_index`, `skin_id`                                                                                      | the planet appears           |
| `run_end`          | `cause` (planet, bot, comet, border, boost), `duration_s`, `mass_peak`, `tier_peak`, `kills`, `killer_tier` | death                        |
| `tier_up`          | `tier`, `time_in_run_s`                                                                                     | reaching a new tier          |
| `perk_offered`     | `tier`, `perk_ids` (comma-separated)                                                                        | cards shown                  |
| `perk_picked`      | `tier`, `perk_id`, `auto` (0/1), `rerolled` (0/1)                                                           | perk chosen                  |
| `moon_hit`         | `dealt` (0/1), `victim_tier`                                                                                | moon hit, sample 1 in 5      |
| `event_start`      | `event_id`                                                                                                  | a cosmic event starts        |
| `ad_offered`       | `placement` (continue, skin, dust_x2, mission_reroll, perk_reroll)                                          | offer shown                  |
| `ad_result`        | `placement`, `accepted` (0/1), `completed` (0/1)                                                            | viewing result               |
| `tutorial_step`    | `step`, `skipped` (0/1)                                                                                     | FTUE step                    |
| `mission_complete` | `mission_id`                                                                                                | mission completed            |
| `shop_purchase`    | `item_id`, `currency`                                                                                       | purchase with stardust       |
| `review_prompt`    | `rank`                                                                                                      | the review flow was launched |
| `signin`           | `ok` (0/1), `auto` (0/1)                                                                                    | Play Games sign-in finished  |
| `cloud_sync`       | `result` (uploaded, downloaded, merged, same, failed)                                                       | a cloud save sync finished   |

Funnels for checking hypotheses: FTUE (lessons acknowledged by encounter), first run → second run, death → continue /
"play again",
tier II → tier III, ad offer → acceptance.

## Appendix B. Verification history and release checks

Historical results describe their recorded source revision, not the current build. Raw logs and captures remain
local artifacts under `Logs/` and `Temp/`. Detailed one-off investigation reports have been consolidated here.

### Baseline verification (November 13, 2026)

Windows, Unity 7000.0.0a16, Test Framework 1.9.0: the first full EditMode run passed 264 of 266;
existing PlayMode scenarios passed 14 of 14; new moon scenarios passed 5 of 7. The moon failures were
`Moons_DefeatClearsSatellites` and `Moons_ContinueDoesNotRetainBrokenMoonFromPreviousLife`: death left
satellite state alive and continue retained a broken moon. Later implementation and verification updates
are recorded in sections 2 and 5; the baseline is not evidence of a current failure.
The baseline also found the demo AdMob App ID and a test/settings target-API mismatch (37 versus 36).
It did not establish an external API requirement. Remote replication, late join, reconnect, Android
performance, traffic and production rewarded delivery were not checked in that run.

### Controlled growth verification (November 16, 2026)

The explicit `GrowthPace_ContinuousFeedingRecordsMilestones` probe runs for 600 simulated seconds at
time scale 8 using actual movement, pickup, magnet and food respawn. A nearest-food pilot starts near food;
opponent collisions, events, gravity, boosts and perks are disabled. Fields are randomized. This is not
a human or Android playtest, and its milestones are not representative match averages.

Plateau diagnostics found eligible, unclaimed trigger food already overlapping the body without a fresh
trigger-enter event. The server-side `PlanetBody.SweepFoodInsideBody` fix uses the normal claim/growth
path every 0.1 s; 4 EditMode and 3 PlayMode sweep checks passed. Four subsequent probe runs had no stalls:
mass 0.35 at 12-21 s, 0.8 at 35-55 s, 1.4 at 84-142 s, 2.0 at 146-234 s, and final mass 3.75-4.20.
These are historical tuning results; section 5 records later revisions and probes. Human growth targets
in section 4 still require a hands-on run. Probe output: `Temp/GrowthPace.txt`; visual capture: `Temp/PerkGrowth.png`.

### Feel and HUD verification (November 18, 2026)

After the section 5 feel revision and the minimap initialization fix, all 609 EditMode tests passed.
The new regression exercises an unmeasured (NaN) layout and verifies that subsequent marker movement
is finite and correct; screenshot review exposed the cached-NaN corner freeze. The full PlayMode run passed 81
checks, skipped the explicit growth probe and the skin-purchase check (this local profile already
owns every skin), and found only an overly strict pixel-rounding assertion in the new HUD check.
After allowing for panel pixel rounding, both new feel/UI checks passed, including live menu,
settings and HUD layouts at logical sizes 1280x2276, 1920x1080 and 2400x1080, with both control hands.
Actual velocity remains independent of mass, the camera/perk framing check passed, and body growth
was verified to advance gradually and settle while mass updates immediately. Menu, settings and
HUD captures are under `Temp/FeelAudit/`.

The separately selected 600-second controlled feeding probe passed: masses 0.35 / 0.8 / 1.4 /
2.0 / 4.0 were reached at 14.6 / 40.4 / 84.2 / 147.6 / 384.8 simulated seconds. End: t=600.0s mass=4.7938; defeated=
False
The pilot uses randomized food, no boosts, no perks, and no opponents or events; these results are
not human-play averages and do not validate section 4's human pace targets. Raw output:
`Logs/GrowthPace.txt`. Phone touch comfort, safe-area behavior and hands-on steering remain device checks.

### Hosted room acceptance

If NGO rejects the host's direct load of Game, shut down the session and return to the
menu with a session error. A player who returns to the menu after either loading failure can start
another match.

Check room creation, code join, Quick Play and late join with independent peers over Relay. Verify ordinary guest
exit leaves the match running. Verify graceful and abrupt host loss return guests to the menu without completing
an active run or changing previously saved progression. Verify a new room and a solo game can start afterward.

### Android startup and rewarded ads (November 15, 2026)

On Sony XQ-BC52, Android 13/API 33, ARM64, a pre-scene Burst crash in
`WeakAssetReferenceLoadingSystem.OnCreate` was traced to an old AOT artifact traversing eight-byte
pointers in four-byte steps. The exact internal compiler-cache defect was not isolated. The build
preprocessor invalidates `Library/BurstCache/Android-Arm` and `Temp/BurstOutput` for this Editor version;
Burst stays enabled. A rebuilt IL2CPP/ARM64 APK passed three cold starts, menu/match, minimum-mass
boost, respawn and return-to-menu checks without a new native crash. Evidence remains under `Logs/`.

Ad consent initialization creates `MobileAdsEventExecutor` before queuing callbacks, avoiding a cycle
where the consent callback waits for the executor that ad initialization would create. Regression,
localization/UI and App ID checks passed; a Google test video unlocked a skin on the same device,
and the unlock persisted after an APK update and restart (version 1.0.1, code 4).
Android App ID: `ca-app-pub-7173647303121367~8143078815`;
rewarded unit: `ca-app-pub-7173647303121367/2914802868`.
Development builds use Google's test unit; `PLANETIO_TEST_ADS` also enables test ads for a release test build.
Production UMP returned "no form(s) configured for the input app ID". Publishing the appropriate AdMob
privacy message and verifying production consent/ad delivery remain release checks. Successful test ads
do not establish production readiness. Reference: [Google UMP setup](https://developers.google.com/admob/unity/privacy).

### Correctness review verification (November 18, 2026)

An independent Windows Editor snapshot passed 608/608 EditMode tests (including Android player-script
compilation) and 83/83 GameFlow PlayMode tests, with no failures or skips. Reports: `Logs/Review.Latest.EditMode.xml`
and `Logs/Review.Completed.PlayMode.xml`. The verification copy uses a separate profile and local port 27931;
the main project keeps its existing profile and port. Main-workspace sources were edited concurrently, so
these results apply to the tested snapshot and do not validate subsequent parallel edits.

Regressions cover qualified leaderboard totals and cloud restore, uploads requested during an active save,
pause/failure handling, and food eaten before deferred Ablative Crust healing. Tier-offer fixture setup and
cold-menu waits were stabilized. UI aspect checks use physical-pixel rounding bounds rather than a fixed
ratio tolerance; the temporary minimap flex-shrink experiment was reverted. Device and real Play Games
acceptance checks remain separate.

### Rules audit verification (November 20, 2026)

After the section 5 rules audit, all 625 EditMode tests passed, including the new `RulesAuditTests` (planet contact,
boost cost, bot food parity and magnet, Comet Rider). The full PlayMode run passed 86 of 88 with one skipped (the
explicit growth probe) and one failure in the new bot-magnet scenario, which was a test flaw (the bot was still growing,
so the food ended inside its body); after the fix the scenario passed on its own. New PlayMode scenarios cover eating an
overlapping planet once the ratio reaches 1.08, the Ablative Crust loot (0.7 of the mass), the Comet Rider cooldown and
the bot magnet on Easy against Medium and Hard. Not done: the growth probe after the magnet refactor (the editor closed
before it could run), a growth probe with comets and bots on, and any device or network-peer check. The loot, magnet and
boost numbers remain hypotheses for playtests.

### Stabilization pass verification (December 8, 2026)

After the network lifecycle, match flow, pool, input and world-director changes, the Editor compiled cleanly, all 645
EditMode tests passed and the full PlayMode suite passed 105 of 105 (182 s). New tests cover the world day number, two
source-structure rules, the moon ring geometry, the pending food piles, session attempts and the run revival gate. Not
done: an Android device run, a WebGL build and browser run, a real UGS and Relay session, and
a growth-pace playtest (no size, speed, zoom or magnet rule changed). The online protocol moved to `planet-io/9`
because the world day is now host-owned. Details: [RefactoringReport.md](RefactoringReport.md).