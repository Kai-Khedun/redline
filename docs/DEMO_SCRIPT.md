# Redline demo script (3 minutes)

The brief's demo (§15), click by click, with what to say. Seven steps, 180 seconds. An automated walk-through of the same clicks lives in `web/e2e/demo.e2e.ts` (`npm run e2e -- demo` in `web/`): it proves every step works on the running stack and prints how long the clicks take without the talking.

This script uses the full version, because step 6 saves things. To let someone explore on their own, send them the [online copy](https://kai-khedun.github.io/redline/) and [the guide](GUIDE.md).

## Before you start (5 minutes, once)

1. Fresh demo data (rehearsals change state: Kayden's card gets minted, Liam may get signed off):

   ```powershell
   docker compose down -v
   ```

   ```powershell
   docker compose up -d
   ```

   Wait until http://localhost:8090 shows the sign-in page (about a minute: the seeder writes the season first).
2. Open **two browser windows** side by side:
   - **Staff:** http://localhost:8090, a normal laptop-size window.
   - **Phone:** an empty window. In step 6 you paste Kayden's link into it and switch DevTools to a phone (F12, then Ctrl+Shift+M, iPhone 12 Pro).
3. In the staff window, press **Open the demo**, open **Match replay** once so the 3D stadium is ready, then sign out: the demo starts on the landing page.
4. Optional: set the zoom to 110% so people at the back can read the numbers.

If anything goes wrong mid-demo, the role menu (top right) signs you in again in one click.

## Before you speak

Leave the landing page on screen while people settle: a real match is playing on it. With an extra minute, scroll through the story: one real 31 km/h sprint, then the 22 players become one player's month, then the two people to talk to.

## 1. Today (0:00–0:20)

**Click:** **Open the demo**. The dot at the edge of the page flies to Sipho.

**Say:** "This is what a coach opens in the morning. It doesn't start with a chart. It starts with two names: talk to Thabo and Sipho, and why, in words anyone can read. Every player is a dot, and only the ones who need a look are lit. The club is fictional and the season is simulated."

## 2. The Why (0:20–1:00)

**Click:** Sipho's name. His dot flies to his page.

**Say:** "In plain words: his morning answers are down, he's jumping lower, and he's training well above what he's used to. The science is one switch away."

**Click:** **Science** at the top.

**Show:** the readiness index and its bars. Each bar is one signal, and they add up exactly to the index.

**Say:** "Readiness 59. The bars show where the other 41 points went. Let's look at the load."

**Click:** the **Load** tab, then **ⓘ How is this calculated?** on the acute vs chronic chart.

**Say:** "Acute vs chronic load, EWMA, 1.59. He sat on the bench for five weeks, then started twice in five days. The drawer gives the formula, the source, and what this does NOT mean: it isn't an injury probability. The research on this ratio is contested, so Redline shows it as context for a conversation, not a risk score." Click **Close**.

## 3. Wellness matters (1:00–1:20)

**Click:** **Today** in the side bar, then Thabo (9).

**Show:** **Wellness & HRV**: his check-ins and HRV are below his own normal range, while his load looks ordinary.

**Say:** "Thabo's training load is fine. His sleep and wellness answers and his HRV are below his own normal, and his jump is down 6%. GPS alone would have missed this. Note the wording: 'below his normal range', never 'stressed'. We report what was measured."

## 4. What-If Planner (1:20–1:50)

**Click:** **Plain** at the top, then **Week planner**. The top line is Sipho's: solid up to today, dashed for next week, amber where it's more than he's used to. Below it the week plays by itself: 23 dots slide along, one day at a time.

**Say:** "Every dot is a player, compared only with their own past month. Next week would be more than usual for Sipho, Dylan and Pieter."

**Click:** drag Wednesday's bar down. The line bends and the dots slide back. Then **Back to the club's plan**, and **Try it for Sipho**.

**Say:** "Make a day easier and you see what it does to everyone, before anyone runs. It can suggest one lighter session, never the match, and the coach decides. The ratios and the rule behind it are under Science."

## 5. Match replay (1:50–2:30)

**Click:** **Match replay**.

**Show:** the camera flies onto the pitch and the match starts by itself. This is real open tracking data (SkillCorner), with fictional player names.

**Click:** scroll to **The big moments** and press Neo Sithole's **Hard stop**.

**Show:** the camera moves in, the picture slows down, and the numbers land: 25 to 4 km/h in 1.3 seconds.

**Say:** "That comes from raw positions, ten a second. Redline finds the biggest bursts, stops and sprints by itself, and leaves out anything too fast to believe, because that's usually the camera losing a player. It can't see collisions. That takes the motion sensor in a vest."

**Click:** scroll to that player's panel under the cards.

**Say:** "Every metre is split by speed, from walking to sprinting, live."

**Click:** scroll down to **Most fast running**, then the top player.

**Say:** "They overtake each other as the match plays. Pick one and the camera follows them. By the end, these live numbers match the server's own totals within 1%."

## 6. Onboarding and the Card Mint (2:30–2:50)

**Click:** **Setup**, then **Invite link** on Kayden Moodley's row. Copy the link into the phone window.

**Show:** Kayden is 17. His guardian already confirmed his consent with their own link (POPIA ss34–35). Enter the **30-15 IFT** result **19.5**, then **Save tests**, then **Mint my card**.

**Say:** "Onboarding is built for a phone: consent, a guardian gate for under-18s, a health screen, baseline tests, and then the Card Mint. Every rating on his card comes from his own tests against a pro reference, with the reference named."

## 7. Privacy flip (2:50–3:00)

**Click:** in the staff window, the role menu at the top right → **Coach**. Open Liam (2) from Today.

**Say:** "Now I'm the coach. The Medical tab is gone, and the API itself answers 403: hiding it in the UI isn't the only protection. It's designed around POPIA, our privacy law. Thank you."

To prove the 403 live, open DevTools (F12) → Console and paste this. It asks for Liam's medical record with the coach's own sign-in and prints the answer, `403`:

```js
fetch('/api/athletes/8/medical', { headers: { Authorization: 'Bearer ' + JSON.parse(localStorage['redline.session']).state.token } }).then(r => console.log(r.status))
```

## If you have more time

- **Your run** (the best one for an audience): press **Try the sample run**, or drop in a run of your own from Garmin or Strava. Then **Your fastest 5 seconds**.
- **Live**: run `.\scripts\live.ps1` before the demo, press **Start a live session**, and let someone scan the code and walk around outside. No phone? Switch on **Ten simulated vests**.
- **Vest files** (Setup, as Head of Performance): press **Try it with a simulated squad** to see a session's file read, matched to players and checked before anything is saved.
- **Return to play** (Physio): Liam on the fourth of five steps, compared with himself before the injury. Signing him off needs his own view ("Ask Liam first") and a reason for any criterion not yet met.
- **Weekly report**: one printable page for the week. **Print / save as PDF**.
- **Data trust**: how much of the data arrived, and what Redline won't show because of the gaps.
- **Athlete app** (role menu → Athlete → Liam): his check-in, his week, and his own return to play in plain words.

## Accessibility notes for the presenter

- Everything works with the keyboard: Tab through the squad and Enter opens a player; in the planner, the arrow keys make a day harder or easier.
- With "reduce motion" switched on in the operating system, the fly-in, the count-ups and the pulses are skipped, and the planner and the replay wait for you to press Play. Every number shows straight away.
