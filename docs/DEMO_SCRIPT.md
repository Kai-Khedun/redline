# Redline demo script (3 minutes)

The brief's demo (§15), click by click, with what to say. Seven steps, 180 seconds. An automated walk-through of the same clicks lives in `web/e2e/demo.e2e.ts` (`npm run e2e -- demo` in `web/`): it proves every step works on the running stack and prints how long the clicks take without the talking.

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
3. In the staff window, sign in as **Head of Performance** and open The Pulse once, so the 3D stadium is cached. Then sign out: the demo starts on the opening page.
4. Optional: set the zoom to 110% so people at the back can read the numbers.

If anything goes wrong mid-demo, the role menu (top right) signs you in again in one click.

## Before you speak

Leave the opening page on screen while people settle: a real match is playing on it. If you have an extra 30 seconds, scroll slowly to the end, where the 22 players turn into the two people to talk to. **Open the command centre** at the bottom signs you in as Head of Performance; so does the first role in the sign-in box.

## 1. Command Centre (0:00–0:20)

**Show:** the Command Centre as it loads. The headline is the first thing you read.

**Say:** "Twenty-five players, fictional club, synthetic season. The headline names who needs a conversation: Thabo and Sipho. Every orb below is a player: colour and shape are today's readiness, ring thickness is acute load, and only the ones who need a look are lit. Today's brief has Liam, coming back from a hamstring."

## 2. The Why (0:20–1:00)

**Click:** Sipho's orb (8, red diamond).

**Show:** the readiness index and the waterfall. Each bar is one component, and they add up exactly to the index.

**Say:** "Readiness 59. The bars show where the other 41 points went: wellness, jump and load each take a share. Let's look at the load."

**Click:** the **Load** tab, then **ⓘ How is this calculated?** on the acute vs chronic chart.

**Say:** "Acute vs chronic load, EWMA, 1.59. He sat on the bench for five weeks, then started twice in five days. The drawer gives the formula, the source, and what this does NOT mean: it isn't an injury probability. The research on this ratio is contested, so Redline shows it as context for a conversation, not a risk score." Click **Close**.

## 3. Wellness matters (1:00–1:20)

**Click:** **Command Centre** in the side bar, then Thabo's orb (9).

**Show:** **Wellness & HRV**: his check-ins and HRV are below his own normal range, while his load looks ordinary.

**Say:** "Thabo's training load is fine. His sleep and wellness answers and his HRV are below his own normal, and his jump is down 6%. GPS alone would have missed this. Note the wording: 'below his normal range', never 'stressed'. We report what was measured."

## 4. What-If Planner (1:20–1:50)

**Click:** **Planner**, then **Sipho Ndlovu** in the table.

**Show:** next week's plan as a calendar and his projected acute vs chronic load. The highlighted days are above the typical range.

**Click:** **Apply suggestion to Sipho Ndlovu**.

**Say:** "The planner runs the same maths forward. The suggestion is a single session swap, never the match, that brings his projected load down without raising his peak; the projection redraws as soon as it's applied. It's labelled as a suggestion with its rule shown: the coach decides. You can also drag any session template onto a day."

## 5. The Pulse (1:50–2:30)

**Click:** **The Pulse**.

**Show:** the camera flies onto the pitch. This is real open tracking data (SkillCorner), with fictional player names.

**Click:** **4×**, then **Play**, then one of the **⚡ Sprint** chips under the timeline.

**Say:** "Every metre is computed live from raw positions: distance, high-speed running, sprints. A lightning trail means a sprint that lasted a full second on camera, the same rule as the sprint meter. The cut-aways in the broadcast are skipped and marked on the timeline."

**Click:** the **Sprint m** column header in Live meters, then the top player's name.

**Say:** "Sorted by sprint distance. Click a player and the follow-cam picks them up. At the end of the match these live meters match the backend's post-session numbers within 1%."

## 6. Onboarding and the Card Mint (2:30–2:50)

**Click:** **Setup**, then **Invite link** on Kayden Moodley's row. Copy the link into the phone window.

**Show:** Kayden is 17. His guardian already confirmed his consent with their own link (POPIA ss34–35). Enter the **30-15 IFT** result **19.5**, then **Save tests**, then **Mint my card**.

**Say:** "Onboarding is built for a phone: consent, a guardian gate for under-18s, a health screen, baseline tests, and then the Card Mint. Every rating on his card comes from his own tests against a pro reference, with the reference named."

## 7. Privacy flip (2:50–3:00)

**Click:** in the staff window, the role menu at the top right → **Coach**. Open Liam (2) from the Command Centre.

**Say:** "Now I'm the coach. The Medical tab is gone, and the API itself answers 403: hiding it in the UI isn't the only protection. It's designed around POPIA, our privacy law. Thank you."

To prove the 403 live, open DevTools (F12) → Console and paste this. It asks for Liam's medical record with the coach's own sign-in and prints the answer, `403`:

```js
fetch('/api/athletes/8/medical', { headers: { Authorization: 'Bearer ' + JSON.parse(localStorage['redline.session']).state.token } }).then(r => console.log(r.status))
```

## If you have more time

- **Return to play** (Physio): Liam's criteria against his own pre-injury numbers. Signing him off needs his own view ("Ask Liam first") and a reason for any criterion not yet met.
- **Weekly report**: one printable page for the week. **Print / save as PDF**.
- **Data trust**: how much of each player's data actually arrived.
- **Athlete app** (role menu → Athlete → Liam): his check-in, his week, and his own return to play in plain words.

## Accessibility notes for the presenter

- Everything works with the keyboard: Tab through the constellation, and Enter opens a player.
- With "reduce motion" switched on in the operating system, the fly-in, the count-ups and the pulses are skipped. Every number shows straight away.
