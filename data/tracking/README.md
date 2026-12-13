# Tracking data for The Pulse

Each folder here is one match in Redline's normalised format: `manifest.json` (pitch, periods, players) plus
`frames.csv.gz` (`frame,period,object,x_m,y_m,z_m,detected`; object 0 is the ball). Coordinates are metres from
the centre spot. The seeder registers every folder as a replay session; the API streams it over SignalR.

| Folder | Source | Licence |
|---|---|---|
| `skillcorner-2017461` | [SkillCorner open data](https://github.com/SkillCorner/opendata), A-League 2024/25 match 2017461, broadcast tracking at 10 fps | MIT, © 2020 SkillCorner (see the folder's `LICENSE`) |

**Player names are fictional.** The importer drops real player ids and names. The home side wears Durban Breakers
names and the away side becomes the fictional Karoo Kestrels. The replay never feeds the squad's season data,
which is fully synthetic.

Broadcast tracking only sees what the camera sees: about 31% of playing time in this match has no tracking
(replays and close-ups, left out as gaps), and about half of the positions are extrapolated (`detected = 0`).
The Pulse shows both.

## Re-creating a dataset

Raw downloads go in `raw/`, which git ignores. Example for the match above:

```powershell
dotnet run --project src/Redline.Seeder -- import-tracking --source skillcorner --match data/tracking/raw/2017461_match.json --tracking data/tracking/raw/2017461_tracking_extrapolated.jsonl --out data/tracking/skillcorner-2017461
```

Metrica Sports sample data (25 Hz CSV, acknowledgement requested) imports the same way with
`--source metrica --home <home.csv> --away <away.csv>`.
