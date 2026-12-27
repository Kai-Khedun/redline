# Tracking players

There are three ways to get a player's movement into Redline. They answer different questions, so start with what you want to know.

| | What you need | What it's good for | What it isn't good for |
|---|---|---|---|
| **A phone, live** | Any phone with a browser | Where someone went, about how far, about how fast | Sprints: a phone knows its position about once a second |
| **A vest's file, after the session** | A squad of 10 Hz vests and their raw export | Session totals that go into each player's load | Watching while it happens |
| **A live tracker** | A device that can send its position over the internet | Watching the squad on the big screen | Load: live numbers are for watching only |

**What has been tested:** all three, with simulated players. No real vest, vest file or tracker has been tried yet, and phones have only been tested in a browser that pretends to be one.

## Phones

1. Run `.\scripts\live.ps1`. It opens Redline on a secure address, because phones only share their location with one.
2. Open **Live** and press **Start a live session**.
3. Each player scans the code, says whether they're 18, types a name and presses start. Under 18, a parent or guardian has to agree first.

The screen has to stay on: a phone stops sharing its location with a web page when it locks. If the signal drops, the phone keeps its positions and sends them when it's back. Its dot waits two minutes.

## Vest files

**Setup → Vest files** (Head of Performance). Choose the export of a session: one file with everybody, or a file for each player. **Try it with a simulated squad** shows how it works without one.

Redline finds who wore each vest and shows you every recording with its totals. Nothing is saved until you press **Import**, and an import can be undone. Before you import:

- **Fill in the minutes.** For a match, say how long each player played. A substitute wears the vest for two hours and may play for twenty minutes.
- **Look at the amber notes.** They point out gaps in the signal, a recording from another day, and a top speed the player has never reached in a test.
- **Say whose an unknown vest is.** Its numbers stay hidden until you do, because they may belong to somebody who said no to GPS.

It reads CSV files with a time, a latitude and a longitude for each reading, with commas or semicolons. The layouts come from Catapult's published code and from public examples of its exports. We don't know yet whether a STATSports export fits.

**How far to trust the numbers.** Redline works everything out from the positions. Distance should be close to your vest system's own. Sprints, top speed and accelerations can differ more, because Redline doesn't use the vest's own speed reading, which is more precise. It also doesn't check how many satellites the vest could see. So compare a player's sessions within one system, and don't pass somebody's return-to-play speed test on GPS alone.

## Live trackers

### Give a tracker its key

**Setup → Live trackers** (Head of Performance). Name the tracker, choose who wears it, and copy the key. It's shown once: Redline keeps only a fingerprint of it. The player must have agreed to live tracking, which is part of **GPS & performance** under **My privacy**. If they're under 18, a parent or guardian has to agree. A yes given before live trackers were added doesn't count until they've read the new text.

Then start a session on **Live** and switch on **The club's trackers**.

### What the tracker sends

About once a second, everything it measured since the last time:

```http
POST /api/track
X-Tracker-Key: rlt_…
Content-Type: application/json

{"fixes":[
  {"t":1797000000000,"lat":-29.828500,"lon":31.030400,"acc":1.5},
  {"t":1797000000100,"lat":-29.828497,"lon":31.030400,"acc":1.5}
]}
```

| Field | Meaning |
|---|---|
| `t` | Time in milliseconds since 1970. Use the satellites' clock, not the device's own |
| `lat`, `lon` | Position in degrees, with at least six decimals: the sixth is about 10 cm |
| `acc` | The device's own estimate of its error, in metres. Positions worse than 25 m are ignored |

Send the oldest reading first, and 1 to 600 readings at a time. After a gap in the signal, send what was saved in several batches.

| Answer | Meaning |
|---|---|
| `200` `{"shown":true}` | It's on the screen |
| `200` `{"shown":false,"why":"…"}` | It arrived and was thrown away: no session is letting trackers in, or the player hasn't agreed |
| `400` | No readings, or too many |
| `401` | Unknown key. It may have been taken away |
| `429` | Too many messages. Wait a minute |

The screen shows two positions a second for each player, whatever the tracker sends.

### What a key can do

It sends one player's positions, and nothing else: it can't read anything. If a tracker is lost, press **Take its key away** and it's a stranger. Redline turns each position into metres from the middle of the session as it arrives, and never stores it.

### Building one

This is an idea, not something we've built. The parts are an ESP32 board (a small computer with Wi-Fi), a GPS receiver that measures ten times a second, a battery and a case. Our estimate is R1,500 to R3,000 for one. It needs Wi-Fi at the pitch, or a phone sharing its connection.

- **Send to an `https` address** anywhere outside your own network. The key travels with every message.
- **In South Africa, ask ICASA** before giving devices with a radio to other people. They may need type approval.
- **Pad it and put it between the shoulder blades,** where vests carry theirs: the sky is clearest there. Check your league's rules before a match.

## Before you believe a new device

Any device can draw a convincing dot. Whether its numbers are right is a separate question, and only a measured course answers it.

1. Measure a straight 100 m and a lap of the pitch with a tape or a measuring wheel.
2. Walk, jog and run each one ten times with the device on, away from tall buildings.
3. Compare its distance with the real one. Write down the average difference and the worst one.
4. For speed, run 30 m through timing gates, or film it at a high frame rate beside marked cones.
5. Do it again on another day: the satellites will be somewhere else.

Until that's done, its numbers are for watching. And don't swap devices in the middle of a season without saying so: two brands can measure the same run differently, which looks like a change in the player.
