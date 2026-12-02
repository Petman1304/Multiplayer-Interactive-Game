# Blind Getaway Playtest Runbook

## Session goal

Check whether a two-player crew can connect, understand the driver and shooter
roles, coordinate through one survival round, and recover from defeat or a
disconnect. Record usability issues separately from bugs. Use the latest
`IntegratedGetaway` scene and matching client builds.

## Session at a glance

- **Players:** 2 (host and client)
- **Time:** 35–45 minutes
- **Build:** Windows development build from the same project revision for both
  players; Editor plus build is acceptable for a local smoke check
- **Scene:** `Assets/Scenes/IntegratedGetaway.unity` (first in Build Settings)
- **Network:** same LAN, host UDP port 7777 reachable through the host firewall
- **Controls:** keyboard and mouse are supported; custom serial controllers are
  optional
- **Voice:** use an external voice call; in-game voice chat is not implemented

## Before inviting players

1. In Unity Hub, open the project with Unity **6000.6.3f1** (the README's target
   version). Confirm packages finish importing and the Console has no compile
   errors. The checked-in `ProjectVersion.txt` currently says **6000.6.2f1**;
   confirm which installed editor the team intends to use before making the
   shared playtest build.
2. In Build Profiles, build a Windows **Development Build** with
   `IntegratedGetaway` first. Give both players the executable made from the
   same build and revision. Keep symbols/logs available to the facilitator.
3. On the host PC, confirm the executable is allowed on the private LAN in
   Windows Firewall. The game uses direct IP over UDP 7777; it has no Relay or
   matchmaking.
4. Ask both players to use **Settings → Keyboard and Mouse** for the baseline
   session. Test custom hardware in a separate pass so input issues are easier
   to identify.
5. Run **Solo Debug** briefly to check that the scene opens and the HUD renders.
   This is only a local smoke check; it does not validate multiplayer.
6. Give the participants the task and observation prompts below. Ask them to
   think aloud, but do not explain a control until they have tried to discover
   it. Note the time and build/revision in the session record.

> If Unity or build setup fails, don't substitute `CoopGetaway` silently. It is
> an earlier prototype with different gameplay and controls. Record the blocker
> and use Solo Debug only for the local scene/input check.

## Facilitator script

### 1. Welcome and baseline — 3 minutes

Tell players: “Work together to survive as long as you can. Please say what you
expect each screen or control to do. I may stay quiet while you explore.” Record
prior experience with co-op driving/shooting games and whether they use a
keyboard/mouse or controller normally.

### 2. Connect and choose roles — 5 minutes

1. Player A enters a callsign and chooses **Host Crew**.
2. Player B chooses **Join Crew**, enters Player A's LAN IPv4, then connects.
   Use `127.0.0.1` only when both instances run on the same machine.
3. Ask players to claim different roles, inspect the lobby, and ready up.
4. The host starts only after both players are ready.

Observe whether players can find host/join, know which address to enter, see
that the other player connected, understand role availability, and discover the
ready/start sequence without coaching. If a step fails, capture the exact screen
text, player, time, and recovery attempt.

### 3. First survival round — 10 minutes

Let the crew play without hints for the first two minutes. Then ask the driver
to steer through bends and traffic while the shooter communicates warnings,
aims, and fires at threats. Observe whether the shooter can interpret bend
direction and distance, whether the driver can act on verbal cues, and whether
both players understand hull, ammunition, balance, police pressure, and defeat
feedback. Let the round end naturally if possible.

Keyboard/mouse reference (share only when the player asks or is stuck):

| Role/action | Input |
| --- | --- |
| Driver steer | A/D or left/right arrow keys |
| Shooter balance | A/D or left/right arrow keys |
| Shooter aim | Move mouse |
| Shoot | Hold left mouse button or Space |
| Reload | R |
| Zoom | Hold right mouse button |
| Settings/release controls | Esc; simulation continues |

### 4. Rematch and role swap — 7 minutes

Have the host return the crew to the lobby. Ask both players to swap roles,
ready again, and start another round. Check that each person can operate the
other role, including the shooter-only navigation cues and driver view. Note
whether the role cards, role release, ready state, and rematch are clear.

### 5. Recovery checks — 5 minutes

If time permits, try one controlled disconnect from the client during the
lobby or round. Verify that the host returns to a usable lobby and that the
client can reconnect. Then try the reverse only if it is safe to restart the
session: host departure should disconnect the client, which can reconnect or
host a new room. Do not treat a network failure as player feedback without
capturing the error and connection context.

### 6. Debrief — 5 minutes

Ask each player separately:

- What was your goal, and was it clear how to start?
- Which moment felt confusing, unfair, or satisfying?
- Could you tell what caused damage or defeat?
- What information did you need from your partner that the game did not show?
- If you could change one thing before another session, what would it be?

## Acceptance checklist

Mark **Pass / Fail / Not run**, include evidence for failures, and avoid marking
unattempted items as passed.

- [ ] Host starts a lobby and the second player joins by LAN IP.
- [ ] A third client is rejected (optional if a third machine is available).
- [ ] Two players cannot occupy the same role; a role can be released/swapped.
- [ ] Start is unavailable until both players are ready.
- [ ] Both players see the same phase, damage, shots/hits, and defeat/rematch.
- [ ] Host and client each successfully play Driver and Shooter.
- [ ] Shooter receives bend direction/distance cues; driver does not receive the
      shooter-only navigator display.
- [ ] Shooting, reload, balance/fall, traffic/barricade damage, and survival
      defeat are understandable and update consistently on both clients.
- [ ] Client departure returns the host to a usable lobby; host departure
      disconnects the client cleanly.
- [ ] Keyboard/mouse controls work without Arduino hardware.
- [ ] No blocking crash, soft-lock, or repeated disconnect during a 10-minute
      round.

The checklist is a manual playtest record, not proof of performance or full
network reliability. Physical-controller validation, longer memory/performance
capture, and broad LAN conditions need separate sessions.

## Issue capture template

Copy one block per issue. Keep observations separate from suggestions.

```text
ID:
Build / revision:
Date and time:
Player / role / host or client:
Severity: Blocker | High | Medium | Low
Area: Lobby | Controls | Driving | Shooting | HUD | Network | Audio | Other
Steps to reproduce:
Expected:
Observed:
Frequency: 1/1 | 1/3 | 2/3 | every time
Screenshot / video / log:
Player quote or observation:
Suggested change (optional):
```

Severity guide: **Blocker** prevents starting or continuing; **High** breaks a
core action or causes frequent desync; **Medium** causes confusion or a
recoverable interruption; **Low** is polish or a minor inconvenience.

## Session record

```text
Date:
Build / revision:
Unity editor used:
Host OS / network:
Client OS / network:
Players and prior experience:
Roles (round 1 / round 2):
Round duration / defeat reason:
Acceptance: Pass __  Fail __  Not run __
Top three findings:
1.
2.
3.
Follow-up owner / action:
```

## Known scope limits

- One Downtown district is implemented; the route repeats in endless survival.
- LAN direct-IP only, UDP 7777; no internet matchmaking, Relay, or auto-discovery.
- No in-game voice; players need a separate way to communicate.
- Solo Debug autopilots are test helpers and do not verify network sync.
- The README documents matching clients as necessary after asset updates; an
  old executable will not include newer game changes.
