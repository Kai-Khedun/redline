# Finding your way around Redline

A map of the app: where to start, what each screen is for, and where to click. Read the first page and you can use it. The rest is for looking things up.

**Open it:** [kai-khedun.github.io/redline](https://kai-khedun.github.io/redline/), on a computer or a phone. No account, nothing to install. You can't break anything: the players are made up, and nothing you enter is saved.

**On this page:** [Five minutes](#the-five-minute-tour) · [The controls](#four-things-that-work-everywhere) · [Who sees what](#pick-who-you-are) · [Every screen](#every-screen) · [The four stories](#four-players-worth-opening) · [Words](#words-you-will-meet) · [Under the hood](#where-things-are-in-the-code) · [If something looks wrong](#if-something-looks-wrong)

---

## The five-minute tour

| | Do this | What you're looking at |
|---|---|---|
| **1** | Open the link and scroll slowly | 22 dots: the players in 36 seconds of a real match. They turn into one player's training, then into the squad |
| **2** | Press **Open the demo** | **Today.** The two players a coach should talk to this morning, and why |
| **3** | Click **Sipho Ndlovu** | His page. Each sentence is one thing that differs from *his own* normal. Click a sentence for the chart behind it |
| **4** | Press **Science** at the top | The same page with its numbers: 59 out of 100, and where the other 41 points went |
| **5** | Press **Plain**, then **Week planner** | Next week, played day by day. Drag a day's bar down and watch the squad move. Then press **Try it for Sipho** |
| **6** | Open **Match replay** | A real match in 3D. Scroll to **The big moments** and press a **hard stop**. Then tap any player to follow them |
| **7** | Change the role at the top right to **Coach** and open Sipho again | The health details are gone. In the full version, the server refuses to send them to a coach |

## Four things that work everywhere

![Today, with the menu on the left and the controls along the top](images/today.png)

- **The menu** is on the left. On a phone it's along the bottom, and **More** holds the rest.
- **Plain / Science**, at the top, changes the wording of the whole app. *Plain* is everyday language. *Science* adds the numbers, units and formulas. It's the same data.
- **The role menu**, at the top right, makes you someone else in one click.
- **ⓘ**, next to a chart, explains it: the formula, where it comes from, and what the number does *not* mean.

<img src="images/phone-today.png" alt="Today on a phone, with the menu along the bottom" width="260">

**Every player is a dot.** The number is their shirt. Bright red or amber means there's a reason to talk to them, and a quiet dot means there isn't. Status is always a shape as well as a colour:

| Shape | Means |
|---|---|
| ◆ Flag | Two signals below this player's normal, or one far below. Talk to them |
| ▲ Caution | One signal below normal. Keep an eye on them |
| ● Ready | Nothing clearly below normal |
| ○ No status | Not enough information to say. Redline shows that instead of guessing |
| × Unavailable | Injured, or not training with the squad |

Three signals decide the status: morning answers, heart-rate variability and jump tests. A jump in training is shown beside them, but never changes the status. The rule is Redline's own design, not a published standard. **MOD** beside a dot means limited availability.

A flag is a reason for a conversation. It never means "don't train", and Redline never predicts injuries.

## Pick who you are

Each role opens a different app. In the full version the server decides what each one may know, and refuses the rest. The online copy gives each role the same answers, but they are recorded files that anyone could open. That's fine only because the players are made up ([more](ONLINE.md#whats-different)).

| Role | Opens on | Can't see |
|---|---|---|
| **Head of Performance** | Today, with everything | Clinical notes, health-screen answers, runs a player keeps for themselves, and anything they haven't agreed to share |
| **Coach** | Today, with status, availability and training | Health numbers, answers and medical notes. A coach gets the reason in a few words, and never learns why something is missing |
| **Physio** | Today, with everything medical | Runs a player keeps for themselves, and anything they haven't agreed to share |
| **Athlete** | My day: their own information, written to them | Everyone else |

Start as Head of Performance. Then switch to Coach on the same page to see the difference.

## Every screen

### Today
*Who should I talk to this morning?*

The headline names them, with the reasons underneath and one picture: **your line**. The blue ribbon is what's normal for that player, and the white line is what they did. Where the line leaves the ribbon on the side that matters, it lights up amber or red.
Below are the squad in formation and the week around the next match.
**Click** the other name to see that player's line, **point** at the line to read any day, and click a dot to open a player.

### A player's page
*What's different about him today?*

![Sipho's page in everyday words](images/player-360.png)

Your line again, now for everything Redline follows: morning answers, heart-rate variability, jump tests and training. It opens on whatever stands out most. Under it are the full charts in tabs, with medical and, for under-18s, growth. Which ones you get depends on your role.
**Click** a tile and the line flows over to it, with its chart below. **Try Science** for the readiness index and the bars that explain it.

![The same page in Science](images/player-science.png)

### Week planner
*What would next week do to everyone?*

![The week planner](images/planner.png)

The headline names whoever ends up well over what they're used to. The line is one player's training: solid up to today, dashed for the week ahead, amber where it goes over. Seven bars are the seven days. Further down, every player is a dot against their own past month: less than usual on the left, more on the right.
**Drag** a bar to make a day harder or easier, and the line bends with it. **Pick** another name to see theirs. **Try it for…** makes the one change Redline suggests. **Back to the club's plan** undoes everything.

### Return to play
*How far back is an injured player?*

![Return to play](images/return-to-play.png)

The line is the player's usual training since the injury: falling while they're out and building up again. Under it are the five steps from injured to playing, and how much of the player's *own* former level has returned. The last step needs two signatures and the player's own view.
**Switch to Science** for the board and each criterion's formula. The Coach can't open this page.

### Match replay
*What did the match demand?*

![Match replay](images/pulse.png)

A real match of open tracking data, with invented names. Distance, speed, sprints, bursts and hard stops are computed from the players' positions and count up as it plays. The TV cameras miss part of the match, so while a player is off camera their distance is estimated, and marked. On a computer the stadium fills the page and the controls float over it.
**Press** 1×, 4×, 16× or ¼× (slow motion), or a player. **Drag** the picture to look around.

![The big moments](images/moments.png)

**The big moments** are the match's biggest bursts, hardest stops and fastest sprints. **Press** a card to watch it: the camera moves in, the picture slows down at the hardest point, and the numbers land on the screen. **Play the best 6** runs them one after another. Collisions aren't here: a position can't show one, only the motion sensor inside a vest can.

![One player's effort](images/effort.png)

**Follow a player** and you get their distance so far, how it splits over five speeds from walking to sprinting (the one they're in now is lit), their bursts and hard stops, and their speed drawn as it happens. **Science** has the view from above, with team shape and heatmaps.

### Your run
*Can I try it with my own data?*

![A run in the stadium](images/your-run.png)

Yes. Drop in a file from Garmin, Strava or a phone (GPX, TCX or CSV) and watch yourself run it again. No file? Press **Try the sample run**. Online, the file is read on your own device and never sent anywhere.

### Weekly report, Data trust and Setup

- **Weekly report:** one page to print. The arrows go back week by week through the season. The small bar beside a player is this week's training, with a mark where their own last week was.
- **Data trust:** how much of the data actually arrived, and what Redline won't show because of the gaps. One thing is estimated: a missing effort rating is filled in from team-mates' ratings of the same session, and marked. The Coach can't open it.
- **Setup:** inviting players, importing a squad, and the thresholds behind every flag. The full version also reads a squad's vest file here, and gives each live tracker its key. Online you can look, but not save.

### My day (sign in as an athlete)
*What does a player see?*

<img src="images/athlete-app.png" alt="The athlete app on a phone" width="260">

Their own line first, then the morning check-in, a rating after each session, their last two weeks and their card. The menu has **My lines** (every chart about them), **My runs** and **My privacy**, which shows who sees what. In the full version, a player can switch any of it off there. Best on a phone.

### Live
*Who is where, right now?*

Players scan a code with a phone and appear as moving dots. The club's own trackers can join too. No phones around? Switch on **Ten simulated vests**. With a whole squad on the pitch, the dots carry shirt numbers and the list has the names: **click** one and the camera follows.
Phones need a server to meet on, so the online copy leaves this page out. [Run the full version](../README.md#run-it-yourself) to try it.

**Want to track real players?** [Tracking players](TRACKERS.md) covers phones, vest files and live trackers, and what each is good for.

## Four players worth opening

The season has four stories built in. Each shows something different.

| Player | Open their page to see |
|---|---|
| **Sipho Ndlovu**, 8 | A jump in training. He was on the bench for five weeks, then started twice in five days |
| **Thabo Mkhize**, 9 | Ordinary training, but his sleep, heart-rate variability and jump are all down. Distance alone would have missed it |
| **Liam Petersen**, 2 | The way back from a hamstring injury. Open **Return to play** as well |
| **Kayden Moodley**, 27 | A 17-year-old who has just joined. Notice how much says "not enough data yet", and when it unlocks |

## Words you will meet

| Word | In short |
|---|---|
| **Load** | How hard a session felt (0–10) × its minutes, in arbitrary units (AU) |
| **Acute vs chronic (ACWR)** | Recent training compared with what the player is used to: a 7-day against a 28-day weighted average, where the newest days count most. 1.0 is the same as usual. Researchers disagree about this ratio and it doesn't predict injury. The app says so |
| **Baseline** | A player's own normal, from their own history. Never the squad's average |
| **HRV** | Heart-rate variability: the small differences in time between heartbeats, measured in the morning |
| **CMJ** | Countermovement jump: a jump test. Jumping lower than usual can mean tired legs |
| **HSR** | High-speed running: metres faster than 19.8 km/h |
| **MD-2** | Two days before match day. MD+1 is the day after |
| **RTP** | Return to play |

## Where things are in the code

| Looking for… | Open |
|---|---|
| A formula, its source and its limits | `src/Redline.Analytics`, one folder per topic |
| A threshold | `src/Redline.Analytics/AnalyticsDefaults.cs`: every number, with where it comes from or a note that it's our assumption |
| The hand-worked answer that checks a formula | `tests/Redline.Analytics.Tests` |
| Who may see what | `src/Redline.Api/Auth/CurrentUser.cs` |
| What the server sends for a screen | `src/Redline.Api`, one folder per feature |
| A screen | `web/src/features`, one folder per screen |
| Reading a vest's file | `src/Redline.Infrastructure/Tracking/VestFileReader.cs`, then `src/Redline.Api/Vests` |
| Phones and trackers, live | `src/Redline.Api/Live` |
| The made-up season | `src/Redline.Seeder` |
| How the online copy works without a server | [ONLINE.md](ONLINE.md) |

A good first read is one number from start to finish: `Load/AcuteChronic.cs` for the formula, its test, then the Load tab on Sipho's page.

**The other documents:** [What we built](WHAT_WE_BUILT.md) explains the science and the design. The [demo script](DEMO_SCRIPT.md) is for presenting it in three minutes. [Tracking players](TRACKERS.md) is for phones, vests and trackers. [Putting it online](HOSTING.md) is for running the full version on a server.

## If something looks wrong

| What you see | Why |
|---|---|
| "Saving is switched off" | The online demo is shared by everyone, so it saves nothing |
| "Not available for your role" | That's the privacy working. Change the role at the top right |
| "Not enough data yet" | Also on purpose: Redline won't guess. It says when there will be enough |
| The replay takes a few seconds to start | It's loading a stadium, a match and the engine that plays it. After the first time it's quick |
| No 3D picture | The browser can't draw 3D. Try a current Chrome, Edge, Firefox or Safari |
| Things don't move | Your device asks for reduced motion, and Redline respects that |
