# Sport-Science Research Notes
### For: athlete-tracking + onboarding analytics demo (football default, rugby union secondary, squad of ~25)

Compiled 2026-12-11. Every claim has a source URL. Anything I could not verify against a source is labelled **[UNVERIFIED]**. Anything that is my own design opinion (not a finding) is labelled **[OPINION]**.

---

## 0. One-paragraph orientation

Monitoring in team sport rests on four data streams: **external load** (what the player did: GPS/LPS distance, speed zones, accels, PlayerLoad), **internal load** (how hard it was for them: sRPE, heart rate), **wellness/readiness** (how they feel: questionnaires, HRV, jump tests) and **context** (fixtures, injuries, rehab stage). The credible approach compares each player to **their own baseline**. The app should show trends and flags that start a conversation. It should not show "injury probabilities". Even the best-known metric (ACWR) is now heavily disputed (see §2).

---

## 1. Internal load: session-RPE, monotony, strain

### 1.1 Session-RPE (Foster et al. 2001)
- The athlete rates the **whole session** on a modified Borg CR-10 scale about **30 min after the session**, answering "How was your workout?" Load = RPE × duration. Source: Foster C, Florhaug JA, Franklin J et al. *J Strength Cond Res* 2001;15(1):109–115. https://paulogentil.com/pdf/A%20New%20Approach%20to%20Monitoring%20Exercise%20Training.pdf (PubMed: https://pubmed.ncbi.nlm.nih.gov/11708692/)
- Modified CR-10 anchors: 0 = Rest, 1 = Very, very easy, 3 = Moderate, 5 = Hard, 7 = Very hard, 10 = Maximal. 6, 8 and 9 have no verbal anchor. Worked example from the review: 87 min × RPE 4 = 348 AU. Source: Haddad et al. 2017, *Front Neurosci* 11:612. https://www.frontiersin.org/articles/10.3389/fnins.2017.00612/full
- Foster 2001 validated sRPE against an HR-based method in cycling and basketball. The relationship was consistent across modes, but sRPE gave higher absolute scores. https://pubmed.ncbi.nlm.nih.gov/11708692/

```text
sRPE_load (AU)  = RPE_CR10 (0–10) × duration_minutes
daily_load      = Σ sRPE_load of all sessions that day     (sum multiple sessions; rest day = 0)
```
(Daily summing of multiple sessions: Afonso et al. 2021, https://pmc.ncbi.nlm.nih.gov/articles/PMC8200417)

### 1.2 Monotony and strain (Foster 1998)
- Foster tracked illness in 25 athletes. He computed load as sRPE × duration, **monotony = daily mean / SD**, and **strain = load × monotony**. Many illnesses followed "individually identifiable" thresholds, mostly in strain. Foster C. *Med Sci Sports Exerc* 1998;30(7):1164–1168, doi:10.1097/00005768-199807000-00023. https://scilit.com/publications/e31bb6480eb258196e899f1d8de4d3d2
- Haddad 2017 restates strain as weekly load × monotony and notes that high monotony with high load has been linked to overtraining and illness. https://www.frontiersin.org/articles/10.3389/fnins.2017.00612/full

```text
over the last 7 calendar days (include zeros for rest days):
weekly_load = Σ daily_load[d-6..d]
monotony    = mean(daily_load[d-6..d]) / SD(daily_load[d-6..d])
strain      = weekly_load × monotony
```
- **Practitioner use:** monotony flags weeks with too little variation between hard and easy days. Strain flags a high-and-monotonous week. Both are individual-trend tools.
- **[UNVERIFIED]** The widely quoted "monotony > 2.0 = risk" cut-off is **not** in the Foster 1998 abstract or the Foster 2001 text I checked. Treat it as a practitioner heuristic, not a law. The 2001 paper only says these indices may indicate "the likelihood of untoward training outcomes". https://paulogentil.com/pdf/A%20New%20Approach%20to%20Monitoring%20Exercise%20Training.pdf
- **Engineering gotcha [OPINION]:** if all 7 days have identical load, SD = 0 and monotony divides by zero. Clamp it, or show "n/a".

---

## 2. Acute:Chronic Workload Ratio (ACWR)

### 2.1 Rolling-average (RA) version — Gabbett 2016
- Acute = 1-week load. Chronic = rolling average of the most recent **3–6 weeks** (the 4-week window is the common default, but Gabbett gave a range). Gabbett TJ. *BJSM* 2016;50(5):273–280. https://pmc.ncbi.nlm.nih.gov/articles/PMC4789704
- **"Sweet spot" ≈ 0.8–1.3** (low risk) and **"danger zone" ≥ 1.5** (high risk). Weekly load increases should stay under ~10%. In unpublished rugby league data, increases of ≥15% were linked to 21–49% injury risk. Gabbett himself warned that the model is population-specific and should be applied to individuals with caution. https://pmc.ncbi.nlm.nih.gov/articles/PMC4789704

```text
ACWR_RA = acute_7d_load / ( Σ weekly_load[weeks 1..4] / 4 )      // coupled: week 1 is in both
```

### 2.2 EWMA version — Williams et al. 2017
- Williams S, West S, Cross MJ, Stokes KA. "Better way to determine the acute:chronic workload ratio?" *BJSM* 2017;51:209–210. https://bjsm.bmj.com/content/51/3/209 (the formula is quoted in Moussa et al. 2019, *BMJ Open SEM* 5:e000573, https://pmc.ncbi.nlm.nih.gov/articles/PMC6863659)

```text
EWMA_today = Load_today × λ + (1 − λ) × EWMA_yesterday
λ = 2 / (N + 1)
  acute   N = 7   → λa = 2/8  = 0.25
  chronic N = 28  → λc = 2/29 ≈ 0.0690
ACWR_EWMA = EWMA_acute_today / EWMA_chronic_today
```
- Murray et al. 2017 (59 elite AFL players, 2 seasons): both models linked very high ACWR (>2.0) with injury. EWMA was **more sensitive** at high ratios and explained more variance. *BJSM* 51(9):749–754. https://bjsm.bmj.com/content/51/9/749.long
- **[OPINION]** The initial seed value of the EWMA is not specified in the sources I could read. Seed it with the mean of the first 7 days (or 28 days for chronic) and **suppress display** until ≥28 days of data exist. Otherwise early values are artefacts.

### 2.3 The critiques (must be reflected in the UI)
- **Mathematical coupling (Lolli et al. 2019):** in a coupled ratio the acute week is a large part of the chronic load. Numerator and denominator are therefore correlated by arithmetic, not only by biology, and the correlation is spurious. *BJSM* 53(15):921–922. https://bjsm.bmj.com/content/53/15/921.abstract
- **Uncoupled ACWR:** exclude the acute week from the chronic window (e.g. chronic = weeks 2–5 or 2–4). Windt & Gabbett called uncoupling "the simplest solution" and cited r ≈ 0.52 coupling in Lolli's 1,000-athlete simulation. *BJSM* 53(16):988–990. https://research.usq.edu.au/item/q53y9/is-it-all-for-naught-what-does-mathematical-coupling-mean-for-acute-chronic-workload-ratios
- **Derived identity (my algebra, worth showing devs):** with a 4-week rolling chronic, `coupled = 4U / (U + 3)`, where `U = acute / mean(weeks 2–4)`. Example: U = 1.5 gives coupled 1.33, and U = 2.0 gives coupled 1.60. **Thresholds are not transferable between versions.** A "1.5" means different things depending on how it was computed.
- Gabbett et al. (cricket fast bowlers) found coupled and uncoupled ratios gave the same injury likelihoods. They also stress that injuries cannot be predicted from a single training variable. (As summarised in Moussa 2019: https://pmc.ncbi.nlm.nih.gov/articles/PMC6863659)
- **Impellizzeri et al. 2020** (*J Athl Train* 55(9):893–901) raise several problems: no causal framework, ratio artefacts, and arbitrary windows. The U-shaped "sweet spot" curve came from pooled unpublished data. A simulation (Bornn et al.) showed the ACWR–injury link can appear even when injury depends only on daily load, so the ACWR may simply be "predicting the upcoming training load". Their article also notes that the **Australian Institute of Sport advised against using ACWR as an injury-risk indicator**. https://pmc.ncbi.nlm.nih.gov/articles/PMC7534938
- Zouhal et al. 2021 editorial: the field is controversial and time windows are arbitrary. The authors do **not** say to abandon simple tools, but call for more research on reliable inputs. *Front Physiol* 12:669687. https://pmc.ncbi.nlm.nih.gov/articles/PMC8138569
- Buchheit's group (Lacome, Simpson, Buchheit 2018) are cautious about ACWR in football. It needs ≥1 year of club data, gives frequent false positives, and breaks down during international breaks. *Aspetar SMJ* vol 7. https://journal.aspetar.com/en/journals/volume-7-targeted-topic-football-revolution/part-1-monitoring-training-status-with-player-tracking-technology

### 2.4 How a responsible app should present ACWR [OPINION, grounded above]
1. Label it **"Load spike indicator"** or **"Acute vs chronic load"**. **Never** use "injury risk %" or "injury probability".
2. Default to the **EWMA**. Offer an **uncoupled RA** toggle and show which method is active next to every value.
3. Show the **two underlying lines (acute and chronic EWMA)** with the ratio as a secondary readout. The absolute load context matters more than the ratio.
4. Shade 0.8–1.3 as a neutral "typical range". Do not shade it green as "safe". Show >1.5 as "rapid increase — review", with the Gabbett 2016 citation in a tooltip and a "contested metric" info link (Impellizzeri 2020).
5. Hide the ratio until ≥28 days of data. Grey it out when compliance (missing days) is low.
6. Pair it with **week-to-week % change**, which is more intuitive for coaches.

---

## 3. Wellness questionnaires

### 3.1 McLean et al. 2010 style (5 items, 1–5)
- Origin: McLean BD et al. *IJSPP* 2010;5(3):367–383, a study of perceptual fatigue during rugby league microcycles. https://pubmed.ncbi.nlm.nih.gov/20861526/
- Typical football implementation: **fatigue, sleep quality, muscle soreness, stress, mood** on a **1–5** scale, where **higher = better**. Anchors: 5 = "very fresh / very restful / feeling great / very relaxed / very positive mood"; 1 = "always tired / insomnia / very sore / highly stressed / highly annoyed-irritable-down". Completed about 30 min before training via a form. Oliveira et al. 2023, *PLoS ONE* 18(7):e0289374. https://pmc.ncbi.nlm.nih.gov/articles/PMC10389715
- World Rugby uses the same 5 domains on a 1–5 scale with descriptive anchors. It warns that poor scores may reflect life stress outside training. https://passport.world.rugby/conditioning-for-rugby/introduction-to-conditioning-adult/managing-the-training-plan/monitoring-the-training-load/wellness-questionnaires/

### 3.2 Hooper & Mackinnon style (4 items, 1–7)
- Hooper et al. 1995 (*MSSE* 27(1):106–112) had elite swimmers log **sleep quality, fatigue, stress and muscle soreness on 1–7, where higher = worse**. Well-being ratings explained more variance in staleness than the physiological markers did, and mid-season sleep/fatigue ratings predicted staleness weeks ahead. https://coachsci.sdsu.edu/csa/vol13/hooper2.htm
- Summing the four items gives the "Hooper Index", range 4–28, lower = better. https://pmc.ncbi.nlm.nih.gov/articles/PMC8637267
- Systematic review (Duignan et al. 2020, *J Athl Train*): studies used 3–8 items on 5-, 7- or 10-point scales. Scale direction varied (11 studies higher = better, 7 lower = better). The clinical meaning of a "wellness z-score of −1" is **unclear**. https://pmc.ncbi.nlm.nih.gov/articles/PMC7534939

### 3.3 z-score versus the athlete's own baseline
```text
for each item i (and for the total):
  baseline = this athlete's values for item i over a rolling window (e.g. previous 28 days, EXCLUDING today)
  require  n_baseline ≥ 10–14 entries          [OPINION]
  z_i      = (x_i,today − mean(baseline)) / max(SD(baseline), SD_floor)
  if scale is "higher = worse" (Hooper): z_i = −z_i   → so negative always means "worse than usual"
```
- Flatt et al. 2018 converted each wellness item to a **within-person z-score** and categorised it as average, better or worse than usual. *Sports* 6(3):93. https://pmc.ncbi.nlm.nih.gov/articles/PMC6162498
- Thresholds: ±1 SD is a sensitive "early detection" band. ±1.64 SD (~90%) and ±2 SD (~95%) are more conservative. A breach should **prompt contextual judgement, not an automatic action**. Rebelo et al. 2026, *Sports Med*. https://link.springer.com/article/10.1007/s40279-026-02417-4
- **[OPINION]** Use an SD floor (e.g. 0.3 on a 1–5 scale). Some athletes answer "3" every day, which gives SD ≈ 0 and huge z-scores. Also show the raw answer next to the z-score.

---

## 4. HRV (lnRMSSD)

### 4.1 Measurement
- Best practice: short (1–5 min) measurements on waking. Use time-domain **lnRMSSD**, not spectral indices. Buchheit 2014, *Front Physiol* 5:73. https://pmc.ncbi.nlm.nih.gov/articles/PMC3936188
- AIS HRV Best Practice Guidelines (2023): measure on waking after voiding the bladder, or use nocturnal data. **Seated/standing** is preferred for waking measures because it limits parasympathetic saturation. 1–5 min recordings are valid, with free breathing and a validated device. Ignore app "diagnoses". https://www.ais.gov.au/__data/assets/pdf_file/0013/1130260/HRV-BPG_FINAL.pdf
- Day-to-day CV of lnRMSSD is **10–20%**, with resting rMSSD CV ≈ 12%. Averaging cuts noise by 1/√n, and only multi-day averages (≥3–4 days) related to performance. https://pmc.ncbi.nlm.nih.gov/articles/PMC3936188
- Plews' thesis: **weekly (7-day rolling) averages** tracked maladaptation better than single days. Use a minimum of **3 valid data points per week**. A falling 7-day CV was seen heading into non-functional overreaching. https://openrepository.aut.ac.nz/items/d7b41d29-e92e-4acf-90ea-ed68d84d6c73/full

### 4.2 Band calculation (AIS method — recommended)
```text
daily:     lnRMSSD_d = ln(RMSSD_d in ms)
trend:     roll7     = mean(lnRMSSD over last 7 days)          // need ≥3 valid values in the window
baseline:  base60    = mean(lnRMSSD over last 60 days)
           CV60      = SD60 / base60 × 100                     // within-athlete CV, %
SWC:       SWC%      = 0.5 × CV60
band:      lower = base60 × (1 − SWC%/100) ; upper = base60 × (1 + SWC%/100)
flag:      roll7 outside [lower, upper]  → meaningful change → interpret with context
```
- AIS defines the SWC as "within athlete CV × 0.5" over a rolling 60-day period. A meaningful change is lnRMSSD outside the 60-day average ± SWC. The AIS dashboard also shows 4- and 28-day averages. (The guide does not spell out the %→absolute conversion; the multiplication above is my implementation.) https://www.ais.gov.au/__data/assets/pdf_file/0013/1130260/HRV-BPG_FINAL.pdf
- Variants: SWC = 0.5 × CV (Le Meur) or 1 × CV (Plews). Buchheit notes there is no evidence that any particular fraction is "the" meaningful one. https://pmc.ncbi.nlm.nih.gov/articles/PMC3936188 . Flatt et al. 2019 used ±0.5 × CV from the first 7 measures of each phase. https://pmc.ncbi.nlm.nih.gov/articles/PMC6572754 . Nakamura et al. 2015 used a fixed 3% SWC. https://pmc.ncbi.nlm.nih.gov/articles/PMC4541125

### 4.3 Interpretation (do not make "higher = better" automatic)
- Read HRV together with resting HR. rMSSD↑ + HR↓ = coping well. rMSSD↓ + HR↑ outside a taper = accumulated fatigue. rMSSD↓ + HR↓ with a large ratio drop is common in high-volume elite training and may indicate overtraining if prolonged. **Saturation**: very high vagal tone (R-R > ~1000 ms) can *lower* HRV without fatigue. Heat acclimation and plasma volume shifts also raise HRV. https://pmc.ncbi.nlm.nih.gov/articles/PMC3936188

---

## 5. External load / GPS

### 5.1 Speed thresholds (men's football)
| Zone | Most common absolute | Official/other | Source |
|---|---|---|---|
| High-speed running (HSR) | **> 19.8 km/h** (5.5 m/s) (studies range 14.4–21.1) | UEFA/FIFA: 20 km/h | https://pmc.ncbi.nlm.nih.gov/articles/PMC9968809 |
| Sprint | **> 25.2 km/h** (7.0 m/s) (studies range 19.8–30) | UEFA/FIFA: 25 km/h; some clubs ≥24 km/h | https://pmc.ncbi.nlm.nih.gov/articles/PMC9968809 |
| EPL (TRACAB 25 Hz) | HID > 5.5 m/s (min dwell 0.5 s); sprint > 7 m/s (min dwell 1 s) | — | Allen et al. 2024 *IJSSC* 19(2):779–787, https://unleash.catapult.com/wp-content/uploads/2024/03/Allen-et-al-2024.-Running-more-than-before-The-evolution-of-running-load-demands-in-the-English-Premier-League.pdf |

- **Individualised options:** sprint at >80/85/90% of the player's peak velocity, or HSR at maximal aerobic speed (MAS), with zones built from the anaerobic speed reserve (ASR = MSS − MAS). Gualtieri et al. 2023 found **limited evidence** that individualised thresholds work better. https://pmc.ncbi.nlm.nih.gov/articles/PMC9968809
- **[OPINION]** Store absolute and individualised zones side by side, and default to absolute zones (19.8/25.2) for squad comparisons.
- EPL running load grew from 2014/15 to 2018/19: HID +12%, sprint distance +15%. Total distance rose only slightly. https://unleash.catapult.com/wp-content/uploads/2024/03/Allen-et-al-2024.-Running-more-than-before-The-evolution-of-running-load-demands-in-the-English-Premier-League.pdf

### 5.2 Accelerations / decelerations
- Harper, Carling & Kiely 2019 (*Sports Med* 49:1923–1947): **3 m/s² was the most common high-intensity threshold (58% of studies)**, with 4 m/s² for "very high". Football shows the largest excess of **decelerations over accelerations**. A full match includes about 178 m of high-intensity accelerating and 162 m of decelerating. Always report the minimum effort duration (0.2–1 s in the literature) and sample rate (≥5 Hz; most studies used 10 Hz). https://pmc.ncbi.nlm.nih.gov/articles/PMC6851047

### 5.3 PlayerLoad (Catapult)
```text
PL_inst = sqrt( (ay_t − ay_{t−1})² + (ax_t − ax_{t−1})² + (az_t − az_{t−1})² ) / 100
PlayerLoad = Σ PL_inst over the session      (AU; accelerometer at 100 Hz)
  ay = anterior-posterior, ax = medio-lateral, az = vertical
PlayerLoad2D = same without the vertical (az) term
PL/min = PlayerLoad / minutes   (intensity)
```
- Catapult defines it as the instantaneous rate of change of acceleration divided by a scaling factor of 100, in arbitrary units. https://support.catapultsports.com/hc/en-us/articles/360000510795-What-is-Player-Load . The formula and 100 Hz sampling are given in Nicolella et al. 2018, *PLoS ONE* 13(2):e0191823 (which prints the /100 inside the root; most literature places it outside). https://pmc.ncbi.nlm.nih.gov/articles/PMC5805236 . Catapult's blog notes the 2D variant omits the vertical axis. https://www.catapult.com/blog/fundamentals-playerload-athlete-work

### 5.4 Metabolic power (di Prampero / Osgnach 2010)
```text
af  = forward acceleration (m/s²), g = 9.81
ES  = tan(90° − arctan(g/af))   (= af/g)                 // "equivalent slope"
EM  = sqrt(af²/g² + 1)                                    // "equivalent mass"
EC  = (155.4·ES⁵ − 30.4·ES⁴ − 43.3·ES³ + 46.3·ES² + 19.5·ES + 3.6) · EM · KT   [J/kg/m], KT = 1.29 (grass)
P   = EC × v                                               [W/kg]
Bands: 0–10 low, 10–20 intermediate, 20–35 high, 35–55 elevated, >55 max (W/kg)
```
- Source: Osgnach et al. 2010, *MSSE* (PubMed https://pubmed.ncbi.nlm.nih.gov/20010116/), PDF text https://scispace.com/pdf/energy-cost-and-metabolic-power-in-elite-soccer-a-new-match-usg77jfmt3.pdf . The polynomial comes from Minetti's uphill running cost, and 3.6 J/kg/m is flat running. (The equations were reconstructed from imperfect PDF text; the ES/EM forms are the standard ones. Double-check before production.)
- ≥20 W/kg ≈ "high metabolic power", roughly equivalent to running at ≥15.5 km/h. Limitations: air resistance is ignored, it is valid only for about ±4.4 m/s², and kicks/jumps/tackles are not captured. https://pmc.ncbi.nlm.nih.gov/articles/PMC5548171 . KT = 1.29 came from recreational runners and may not suit elite players. https://www.ncbi.nlm.nih.gov/pmc/articles/PMC7766422/
- **[OPINION]** In the UI, mark metabolic power as an "estimated energetic cost". Do not present it as measured.

### 5.5 Sample rates
- Catapult Vector S7: **10 Hz GPS/GLONASS/SBAS or 18 Hz GPS**. IMU data at **100 Hz** (S7 accel samples at 1 kHz). UWB LPS available. https://www.catapult.com/products/vector
- STATSports Apex: a 10 Hz multi-GNSS unit and an 18 Hz GPS-only unit. Distance bias is ~1–2% and peak-speed bias ~2%, both "good" (<5%). Beato et al. 2018, *Front Physiol* 9:1288. https://pmc.ncbi.nlm.nih.gov/articles/PMC6161633
- Optical (TRACAB) 25 Hz in the EPL (Allen 2024, above). LPS (ZXY) 20 Hz (Baptista 2019, below). Metrica sample tracking is 25 Hz (frames 0.04 s apart — I verified this directly in the CSV, §10).

### 5.6 Typical elite men's football match values (for the synthetic data generator)
**Measured values from the literature (full matches):**

| Position | Total dist (m) | >19.8 km/h (m) | >25.2 km/h (m) | Accels (count, >2 m/s²) | Decels (count) | Source |
|---|---|---|---|---|---|---|
| Centre-back | 10,592–10,865 | 431–512 | 64–74 | 60–63 | 54–60 | Baptista 2019 (Norwegian elite, LPS 20 Hz) https://pmc.ncbi.nlm.nih.gov/articles/PMC6448870 |
| Full/wing-back | 10,843–11,143 | 839–977 | 195–237 | 77–83 | 86–87 | same |
| Central mid | 11,821–12,009 | 611–643 | 95–101 | 56–62 | 64–69 | same |
| Centre-forward | 10,724–10,733 | 835–931 | 165–209 | 80–83 | 73–78 | same |

| Position (La Liga team, friendlies, 1 Hz GPS) | Total (m) | >19.8 km/h (m) | >25.1 km/h (m) | Max speed (km/h) |
|---|---|---|---|---|
| CD | 10,206 ± 1,067 | 591 ± 218 | 247 ± 152 | 27.7 ± 1.7 |
| FB | 10,452 ± 1,063 | 931 ± 375 | 494 ± 249 | 29.2 ± 2.7 |
| CM | 11,154 ± 1,117 | 640 ± 206 | 208 ± 132 | 26.0 ± 2.1 |
| WM | 11,321 ± 1,238 | 1,016 ± 252 | 482 ± 183 | 29.3 ± 2.3 |
| FW | 10,726 ± 879 | 966 ± 247 | 505 ± 188 | 29.3 ± 2.0 |
Source: Mallo et al. 2015, *J Hum Kinet* 47:179–188. https://pmc.ncbi.nlm.nih.gov/articles/PMC4633253 (1 Hz GPS underestimates peak speed. The same paper reports ~10 maximal accels >2.78 m/s² per match and a peak accel of 3.6 ± 0.4 m/s².)

- Across studies, HSR is about **618–1,001 m** and sprint about **153–295 m** per match. Peak match sprint speed is **32.0 ± 1.0 km/h**. https://pmc.ncbi.nlm.nih.gov/articles/PMC9968809
- Older EPL Prozone data, high-intensity running (>14.4 km/h): WM 3,138 m, CM 2,825, FB 2,605, FW 2,341, CD 1,834. Bradley et al. 2009, *J Sports Sci* 27(2):159–168. https://sure.sunderland.ac.uk/id/eprint/3478/
- Women's reference (Finnish national level, Polar 10 Hz): CB 9,275 m to WM 10,797 m. Sprint >23 km/h is 45–136 m. Peak speed is 25.8–27.7 km/h. https://pmc.ncbi.nlm.nih.gov/articles/PMC10286603/

**Suggested generator priors (mean ± SD per 90 min) [OPINION, derived from the tables above]:**

| Pos | TD | HSR 19.8–25.2 | Sprint >25.2 | Peak km/h | Accels >3 m/s² | Decels <−3 m/s² |
|---|---|---|---|---|---|---|
| GK | 5,500 ± 500 | 60 ± 30 | 5 ± 5 | 24 ± 1.5 | 3 ± 2 | 3 ± 2 |
| CB | 10,000 ± 600 | 400 ± 100 | 120 ± 60 | 30.5 ± 1.0 | 10 ± 4 | 14 ± 5 |
| FB | 10,700 ± 600 | 650 ± 150 | 280 ± 100 | 32.0 ± 1.0 | 14 ± 5 | 18 ± 6 |
| CM | 11,500 ± 700 | 550 ± 130 | 140 ± 70 | 30.5 ± 1.0 | 11 ± 4 | 15 ± 5 |
| WM/W | 11,100 ± 700 | 700 ± 150 | 320 ± 110 | 32.5 ± 1.0 | 15 ± 5 | 19 ± 6 |
| FW | 10,600 ± 600 | 650 ± 150 | 290 ± 110 | 32.0 ± 1.0 | 14 ± 5 | 17 ± 6 |

[OPINION/UNVERIFIED] The GK row and the >3 m/s² counts are my estimates (decels > accels per Harper 2019). Training days are generated as a % of match demand by microcycle day (e.g. MD-1 low, MD-3/-4 high). I did not source specific MD-x percentages.

### 5.7 Rugby union (senior)
| Metric | Forwards | Backs |
|---|---|---|
| Total distance, international | 5,759 ± 731 m | 6,792 ± 446 m |
| Total distance, pro club | 5,476 ± 581 m | 6,316 ± 446 m |
| m/min, international | 67.6 ± 3.6 | 75.1 ± 4.6 |
| HSR (club) | ~231–397 m | ~509–537 m |
| Sprint distance (club) | 121 ± 112 m | 333 ± 122 m |
| Contacts/match (club) | 31 ± 14 | 16 ± 7 |
Source: Bridgeman & Gill 2021, *Sports Med Open* 7:15 (no pooled meta-analysis; thresholds vary by study). https://pmc.ncbi.nlm.nih.gov/articles/PMC7900280 . **[OPINION]** Rugby needs a "collisions/contacts" metric (accelerometer impacts), which football does not.

---

## 6. Neuromuscular and baseline testing

| Test | What it gives | Typical elite male football values | Source |
|---|---|---|---|
| CMJ (force plate) | Jump height; **RSImod = jump height / contraction (time-to-take-off) time**; **FT:CT = flight time / contraction time** | Height: senior pros, study means 33.6–57.2 cm (most 36–46 cm). National team 39.4 ± 5.2 cm | https://link.springer.com/article/10.1007/s40279-024-02071-8 ; Haugen 2013 below |
| 10 m / 20 m / 40 m sprint | Acceleration, max speed | National team: 0–10 m 1.51 s, 10–20 m 1.24 s, 20–30 m 1.14 s, 30–40 m 1.13 s (photocell, foot-release start → fast 0–10 m). Peak velocity 8.8–9.0 m/s between 20–40 m | Haugen et al. 2013 *IJSPP* 8:148–156 https://uia.brage.unit.no/uia-xmlui/bitstream/handle/11250/139059/Haugen-2013-Anaerobic%20Performance%20Testing%20of%20P.pdf?sequence=1 |
| 30-15 IFT | V_IFT (km/h) = last completed stage. Start 8 km/h, +0.5 km/h per 30 s stage, 40 m shuttle, 15 s walking recovery | **[UNVERIFIED]** elite male ~19–21 km/h (commonly quoted, not confirmed in sources read) | https://www.scienceforsport.com/30-15-intermittent-fitness-test |
| Yo-Yo IR1 | Distance (m); 2 × 20 m shuttles with 10 s active recovery | **[UNVERIFIED]** top-level pros ~2,200–2,800 m. Bangsbo 2008 confirms performance rises with competitive level | https://www.doi.org/10.2165/00007256-200838010-00004 ; https://en.wikipedia.org/wiki/Yo-Yo_intermittent_test |

- **CMJ monitoring:** FT:CT and RSImod are near-identical (r ≈ 0.94), so **report one, not both**. Use the take-off-velocity method (RSImod_TOV), because leg-tucking inflates flight time. Between-day CV is about 2–9% (FT:CT ~5.5%, RSImod ~6%). McMahon, Lake & Comfort 2018, *Sports* 6(3):81. https://pmc.ncbi.nlm.nih.gov/articles/PMC6162366/
- **Feeding individual thresholds:**
  - Max sprint speed (MSS) from testing or the match max → sprint zone at ≥ 90% MSS (or 80–85%). https://pmc.ncbi.nlm.nih.gov/articles/PMC9968809
  - V_IFT → running drill targets (V_IFT is **not** MAS: athletes keep accelerating beyond VO2max). https://www.scienceforsport.com/30-15-intermittent-fitness-test
  - CMJ readiness baseline = **mean of the athlete's previous k tests** (default k = 6, min 2, today excluded), each test = mean of the best 2 of 3 trials → weekly readiness check against the athlete's own SWC/TE. Averaged height is more sensitive than the highest jump (Claudino et al. 2017, *J Sci Med Sport* 20:397–402, https://pubmed.ncbi.nlm.nih.gov/27663764/). RTP reference = mean of the last 3–4 pre-injury tests (label it "pre-injury best" if a best is used instead).
  - **Correction (2026-12-11, Phase 1 review):** an earlier version said "mean of the best 2–3 sessions". With ~20 weekly tests the season's best 2–3 sit ~1.5 SD above typical, so most of the squad would read as a CMJ drop. Don't use it for ongoing monitoring.
  - Return-to-play running targets are set as % of the player's own pre-injury/match demands (see §11). https://pmc.ncbi.nlm.nih.gov/articles/PMC6818668

---

## 7. Statistics for monitoring

```text
z            = (x − mean_individual_baseline) / SD_individual_baseline
SWC (team)   = 0.2 × between-athlete SD          (Cohen d = 0.2)
SWC (indiv.) = 0.3 × within-athlete typical variation   (was 0.5 before 2011)
TE           = SD(test2 − test1) / √2           (typical error = within-subject SD)
"real" change: |Δ| > SWC AND |Δ| clearly exceeds TE (ideally TE < SWC/2)
```
- SWC definitions: Hopkins 2004, "How to interpret changes in an athletic performance test", *Sportscience* 8:1–7. https://www.sportsci.org/jour/04/wghtests.pdf
- Typical error is the within-subject SD (= standard error of measurement). The SD of difference scores is √2 × TE. https://www.sportsci.org/resource/stats/precision.html
- Buchheit: the ideal is TE < ½ SWC, so any change > SWC is almost certainly real. Resting vagal-HRV SWC is about 3%. https://pmc.ncbi.nlm.nih.gov/articles/PMC3936188
- Lacome/Simpson/Buchheit: compare each player to **their own history**. Normalise to team/position **median** in small groups. Report changes in plain words ("possible small decrease"). For a submax HR run, TE ≈ 3% and SWC ≈ 1%, and temperature shifts HR by ~1% per 10 °C. https://journal.aspetar.com/en/journals/volume-7-targeted-topic-football-revolution/part-1-monitoring-training-status-with-player-tracking-technology
- **Traffic lights:** Robertson, Bartlett & Gastin 2017 (*IJSPP*) argue that RAG systems are popular but have weak evidence. Thresholds are rarely justified (SD vs CV vs SWC give different flags), validation is hard because injuries are rare, and systems tend to be over-conservative. They call for individual baselines, z-scores and evidence-based boundaries. https://core.ac.uk/download/84311749.pdf
- Bailey 2019: favour **single-subject designs**, deal with heteroscedasticity, return data quickly, and keep visuals clear and undistorted. https://link.springer.com/content/pdf/10.1007/s42978-019-00042-4.pdf
- Threshold menu: ±1 SD (sensitive, early detection) through ±2 SD (conservative, RTP decisions). Type I errors cause needless training changes and Type II errors miss maladaptation. https://link.springer.com/article/10.1007/s40279-026-02417-4

**[OPINION] Recommended RAG rule for the demo:** Green = within ±1 SD (or within SWC). Amber = beyond 1 SD in the bad direction on one domain. Red = beyond 2 SD on one domain, or amber on ≥2 of {wellness, HRV, CMJ} on the same day. Red means "talk to the player", **not** "don't train".

---

## 8. Onboarding and compliance

### 8.1 What a good athlete onboarding flow captures [OPINION, informed by the sources cited]
1. **Identity and role:** name, DOB, position, dominant foot, squad. Guardian link if under 18.
2. **Privacy notice + granular consent** (POPIA s18 content: what, who, why, optional/compulsory, consequences of refusing, cross-border transfers, rights to access/correct/object/complain to the Information Regulator). https://popia.co.za/section-18-notification-to-data-subject-when-collecting-personal-information/
   - Separate toggles: GPS performance data / health & medical / HRV & wellness / sharing with national team or agents / research use. Each toggle must be withdrawable.
3. **Medical history screen** (prior injuries, surgeries, current issues, medications, cardiac screening status). Access restricted to medical staff (see s32 confidentiality below).
4. **Baseline tests:** anthropometrics, CMJ, 10/20/30/40 m sprint, 30-15 IFT or Yo-Yo IR1, plus MSS. These set the individual zones in §6.
5. **Device pairing:** GPS pod ID, HR strap, HRV app/sensor (with protocol coaching: waking, seated, 1–5 min).
6. **Wellness setup:** choose the questionnaire (1–5 McLean style recommended) and reminder time (e.g. 30 min pre-session). Explain that the first 2–4 weeks build their baseline.
7. **Notification preferences:** channel, quiet hours, who sees flags.
8. **Youth extras:** guardian consent, growth tracking (height every 3–4 months), maturity estimate (Khamis-Roche % predicted adult height).
- **Staff onboarding:** role (coach / S&C / physio / doctor / analyst), with role-based access. Coaches see readiness summaries, not raw medical notes [OPINION].

### 8.2 South Africa — POPIA
- **Health is "special personal information"** (s26), alongside biometrics, religion, race, etc. Processing it is **prohibited** unless an authorisation applies. https://popia.co.za/section-26-prohibition-on-processing-of-special-personal-information/
- **s27 general authorisations:** consent; establishing/defending legal rights; international law; research/statistics with safeguards; information deliberately made public; or the specific conditions in ss28–33. https://popia.co.za/section-27-general-authorisation-concerning-special-personal-information/
- **s32 (health):** health data may be processed by medical professionals, healthcare institutions, insurers, schools, and employers (for reintegration/support of sick or incapacitated workers), among others. It must be handled by people bound by a **duty of confidentiality** (professional, legal or a written agreement). https://popia.co.za/section-32-authorisation-concerning-data-subjects-health-or-sex-life/
- **Consent definition:** "any voluntary, specific and informed expression of will". **Child** = under 18. **Competent person** = someone legally able to consent for the child. https://popia.co.za/section-1-definitions/
- **Children (ss34–35):** processing children's information is prohibited unless an exception applies, chiefly **prior consent of a competent person** (parent/guardian). https://popia.co.za/section-35-general-authorisation-concerning-personal-information-of-children/
- **Cross-border transfer (s72):** allowed if the recipient is bound by substantially similar protection, or with consent, contract necessity, etc. This matters if the demo is hosted on a non-SA cloud region. https://popia.co.za/section-72-transfers-of-personal-information-outside-republic/
- **Security (s19):** reasonable technical and organisational measures, ongoing risk identification, and generally accepted info-sec practice. https://popia.co.za/section-19-security-measures-on-integrity-and-confidentiality-of-personal-information/
- **Breach notification (s22):** notify the Regulator and the data subject as soon as reasonably possible. https://popia.co.za/section-22-notification-of-security-compromises/
- **Power imbalance:** clubs are employers, so it is questionable whether an athlete's consent is truly "freely given" (UK/EU analysis by Lewis Silkin 2026). Employment-based conditions may be a better basis, documented with a DPIA. https://www.lewissilkin.com/en/insights/2026/05/28/wearable-technology-in-elite-sport-legal-considerations . **[OPINION]** The same logic applies to POPIA's "voluntary" requirement. The demo should show consent as granular and revocable, with a "this will not affect selection" statement.

### 8.3 GDPR equivalent (brief)
- Art. 9: health and biometric data are special categories. The main exceptions include **explicit consent** (9(2)(a)), employment law obligations (b), and health care under professional secrecy (h). https://gdpr-info.eu/art-9-gdpr/
- Art. 8: for online services the child consent age is **16** (member states may lower it to 13). Below that, a parent must consent and the controller must make reasonable verification efforts. https://gdpr-info.eu/art-8-gdpr/
- EU AI Act angle: inferring stress/emotion from physiological data in a workplace may fall under banned emotion recognition. https://www.lewissilkin.com/en/insights/2026/05/28/wearable-technology-in-elite-sport-legal-considerations

### 8.4 Youth-athlete considerations
- Growth rate drives injury pattern. Fast growth (>7.2 cm/yr) raised growth-related injury risk around peak height velocity (PHV). Osgood-Schlatter and Sever's peak pre/circa-PHV, and spondylolysis peaks post-PHV. Measure height **every 3–4 months**. Khamis-Roche is a practical maturity estimate. Monasterio et al. 2024, *Biol Sport* 41(1). https://pmc.ncbi.nlm.nih.gov/articles/PMC10765440/
- **[OPINION]** For U18 profiles: guardian consent gate, no public leaderboards, a growth-velocity chart, and bio-banding (group by maturity, not birth year) as an optional view.

---

## 9. Competitor landscape (one line each)

| Vendor | What it is / known for | Source |
|---|---|---|
| **Catapult** | Market-leading wearables. **Vector** (S7 outdoor GNSS 10/18 Hz + 100 Hz IMU + UWB LPS; T7 indoor). **Catapult One** is a cheaper pod + app for amateur/youth teams. Video via Pro Video/**Thunder**. Owns the PlayerLoad metric | https://www.catapult.com/ ; https://www.catapult.com/products/vector ; https://onesupport.catapultsports.com/hc/en-us/articles/7443837028879-Catapult-One-Overview |
| **Kitman Labs (iP)** | "Intelligence Platform": medical EMR + RTP, concussion, performance planning, data integrations, dashboards. Used by the Premier League, MLS, RFU, Chelsea, Leverkusen | https://www.kitmanlabs.com/ |
| **Teamworks AMS (ex-Smartabase)** | Flexible, form-driven athlete management/health analytics. Strong in Olympic sport and military. Teamworks acquired Smartabase (Brisbane, est. 2003) in Jan 2023 | https://explore.teamworks.com/transition-ams ; https://www.aap.com.au/aapreleases/cision20230111ae83230/ |
| **STATSports (Apex / Sonra)** | GNSS pods + Sonra software, 70+ live metrics. Claims 1,200+ elite teams (Arsenal, All Blacks) | https://statsports.com/sonra ; https://pmc.ncbi.nlm.nih.gov/articles/PMC6161633 |
| **KINEXON** | UWB local positioning (PERFORM LPS), IMU and GPS. Strong in indoor sports. Also league products (semi-automated offside, ball tracking) | https://kinexon-sports.com/ |
| **Zone7** | AI "injury risk forecasting" with daily email alerts from GPS/HR/medical data. Getafe self-reported large injury drops; scientists quoted are sceptical; users call it "not a deciding tool" | https://www.espn.com/soccer/story/_/id/37613690/algorithm-really-predict-injuries |
| **Hudl** | Video-first (Sportscode, Wyscout, StatsBomb). Also wearables (WIMU, Titan) and the Signal monitoring platform | https://www.hudl.com/ |

**Gaps a fresh demo could exploit [OPINION]:**
1. **Honest uncertainty:** none of the marketing shows TE/SWC bands or "why this flag". Show the maths behind each flag in one tap.
2. **ACWR done responsibly:** method toggle, coupling explained, and no fake injury %. This sets it apart from black-box "risk scores".
3. **Onboarding + consent as a first-class UX** (granular POPIA consent, guardian flow), where most AMSs bolt on forms.
4. **Integrated RTP "control-chaos" tracker** that links GPS targets to rehab phases.
5. **Affordable / African context:** South African clubs, schools and academies (rugby especially) are under-served by premium pricing (assumption, not researched).
6. **Youth growth module** (PHV, growth velocity), which few generic dashboards highlight.

---

## 10. Open data for realism

| Dataset | Content / format | Licence & use in a demo | Source |
|---|---|---|---|
| **Metrica Sports sample-data** | 3 anonymised matches. Games 1–2: tracking + events as CSV. Game 3: EPTS FIFA format tracking + JSON events. Coordinates normalised 0–1 on a 105 × 68 m pitch. **25 Hz** (I verified frame spacing of 0.04 s in the Game 1 CSV) | No formal licence named. Says "be responsible" and asks for acknowledgement if used publicly. **OK for a demo with attribution; no explicit commercial grant** | https://github.com/metrica-sports/sample-data |
| **SkillCorner opendata** | 10 A-League 2024/25 matches of broadcast tracking (**10 fps**, JSONL), dynamic events, phases, season physical aggregates (CSV), some body-pose data | **MIT licence** (© 2020 SkillCorner). Credit requested. **Best licence for a demo** | https://www.github.com/SkillCorner/opendata ; https://github.com/SkillCorner/opendata/blob/master/LICENSE |
| **StatsBomb open data** | Events, lineups, 360 freeze-frames; JSON | Free for research/analysis. Must credit StatsBomb and use their logo. Full terms in LICENSE.pdf (not reviewed). **Events only — no GPS load** | https://github.com/statsbomb/open-data |
| **SoccerMon** (Simula) | 2 Norwegian elite women's teams, 2020–21. 33,849 subjective reports (sRPE, wellness 1–5, readiness 1–10, injuries, illness) + 10,075 GPS sessions (STATSports, **10 Hz** GNSS, 100 Hz IMU). Parquet/CSV/JSON, ~93 GB | **CC BY 4.0**, attribution required. **The best real wellness + GPS source** for calibrating synthetic data | https://pmc.ncbi.nlm.nih.gov/articles/PMC11139986 |
| **PMData** (Simula) | 12 people, 3 months: Fitbit (HR, sleep, steps) + PMSys wellness (1–5) + sRPE + injury reports | **CC BY 4.0** | https://datasets.simula.no/pmdata |

**[OPINION]** Use SoccerMon to fit realistic distributions (wellness autocorrelation, sRPE ranges, compliance gaps), then generate a fully **synthetic** 25-player squad. Use Metrica/SkillCorner tracking for a "match replay" pitch visual. Do not present any real dataset's players as the demo squad.

---

## 11. "Breathtaking but credible" feature ideas (max 10) [OPINION]

1. **Readiness constellation:** each player is a node whose glow is driven by the z-scores of wellness, HRV (7-day vs SWC band) and CMJ. Tap to see the exact maths (z, SWC, TE).
2. **Twin-line load river:** acute vs chronic EWMA as two flowing ribbons per player, with ACWR as a thin readout and a method toggle (EWMA / uncoupled RA). Includes a "Why is this contested?" explainer card (Impellizzeri 2020).
3. **HRV band chart (AIS method):** daily dots, 7-day line and the 60-day ±0.5·CV band, with Buchheit's HR+HRV interpretation matrix as hover text.
4. **Speed-zone heat pitch:** Metrica/SkillCorner 25/10 Hz replay with HSR (>19.8) and sprint (>25.2) segments lit up, and an individual-zone toggle (% of MSS).
5. **Return-to-play "control → chaos" ladder:** 5 phases (Taberner 2019) with GPS targets as % of the player's own pre-injury demands, plus the Ardern 2016 RTS continuum (participation → sport → performance) and a shared-decision sign-off. https://pmc.ncbi.nlm.nih.gov/articles/PMC6818668 ; https://bjsm.bmj.com/content/50/14/853
6. **Microcycle planner:** drag sessions onto MD-4…MD+1 and see projected weekly load, monotony and strain update live before the week happens.
7. **Consent centre:** a visual map of which data each staff role can see, with revocable toggles and a POPIA s18 notice rendered as plain language.
8. **Squad "signal vs noise" view:** every metric shows its TE; changes smaller than TE are rendered faded ("noise"), which teaches staff statistics through design.
9. **Youth growth tracker:** height velocity curve, a PHV window alert and bio-banding groups.
10. **Morning brief:** a 3-sentence auto-summary per player ("Possible small decrease in CMJ; wellness normal; HRV within band → train as planned, monitor"), using Buchheit-style plain-language magnitude wording.

---

## 12. LEARNINGS — rules every change should follow

1. **Never label ACWR (or any load metric) as injury probability/risk %.** Call it a load-change indicator and cite the contested evidence (Impellizzeri 2020; the AIS advises against using it for injury risk).
2. **Always show which ACWR method is used** (EWMA λ = 2/(N+1) with N = 7/28, or coupled/uncoupled RA). Never compare thresholds across methods (coupled = 4U/(U+3)).
3. **Suppress ACWR / chronic EWMA until ≥28 days of history**, and flag low-compliance windows. Zero-load rest days count as 0, not missing.
4. **Baselines are per athlete, never squad-wide.** z-scores, SWC bands and HRV bands use the athlete's own rolling window (wellness ~28 days; HRV 60 days). Squad comparisons use the median, and only for standardised drills/matches.
5. **Respect scale direction.** Hooper (1–7) is higher = worse and McLean (1–5) is higher = better. Normalise so negative z always means "worse than usual".
6. **Guard against division by zero.** Monotony with SD = 0 and z-scores with SD ≈ 0 need an SD floor or an "n/a". Never emit Infinity/NaN to the UI.
7. **HRV must be lnRMSSD, trended as a 7-day rolling mean with ≥3 valid values**, and compared to a 60-day mean ± 0.5 × CV band. Never flag on a single day's reading. Never assume higher HRV = better (saturation).
8. **Every flag must expose its evidence:** the value, the baseline, the threshold, the TE/SWC and the source. No black-box scores.
9. **Flags start conversations, they don't make decisions.** The UI copy must never say "do not train" automatically. Red means "review/talk to player"; RTP sign-off is a shared, human decision.
10. **Speed/accel thresholds are config, not constants.** Default to 19.8 / 25.2 km/h and ±3 m/s². Store the device sample rate and minimum effort duration with every session, and allow individualised zones (% MSS).
11. **Health data = special personal information (POPIA s26).** Enforce role-based access (medical notes visible only to staff with a confidentiality duty), granular revocable consent, guardian consent for under-18s, an audit log, and a cross-border hosting notice.
12. **Synthetic data must be labelled synthetic,** and any open dataset must carry its attribution (StatsBomb logo/credit, SkillCorner MIT credit, Metrica acknowledgement, SoccerMon/PMData CC BY).
