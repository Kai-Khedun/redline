// Athlete-facing privacy copy (POPIA s18). Shared by onboarding, the guardian page and the athlete's Consent Centre, so
// they never drift. Plain language: what is collected and from where, who sees it, why, what's optional, what happens
// if you say no, where it's stored and for how long, and your rights. Every "who sees what" line must match what the
// API actually returns for that role: change the API and this file together.

export type ConsentType = "GpsPerformance" | "HealthMedical" | "HrvWellness" | "ExternalSharing" | "Research";

export const CONSENT_ORDER: ConsentType[] = ["GpsPerformance", "HrvWellness", "HealthMedical", "ExternalSharing", "Research"];

export const CONSENT_TEXT: Record<ConsentType, { title: string; what: string; ifNo: string }> = {
  GpsPerformance: {
    title: "GPS & performance",
    what: "Your GPS vest data from training and matches, how hard each session felt (RPE), and your jump and sprint tests. Used to plan your training load and to build your Athlete Card. We keep totals for each session (distance, fast running, sprints, top speed, accelerations), never where you were. If you wear a live tracker, staff can watch your name, position and speed on a screen during the session; none of that is kept. If you keep a run you recorded yourself, only you can open it, and it stays until you delete it.",
    ifNo: "We don't track your training load or make your card, and you can't keep new runs of your own. Coaches see \"not available\", with no reason given. The head of performance and the medical team can see that this consent is off, so they don't ask you for that data.",
  },
  HrvWellness: {
    title: "HRV & wellness",
    what: "Your 30-second morning check-in (fatigue, sleep, soreness, stress, mood) and your morning heart-rate variability. Compared only with your own usual, to notice when you're not quite yourself.",
    ifNo: "No check-ins are asked for or stored. Without them Redline can't give you a readiness status: coaches see \"readiness not available\", with no reason given. The head of performance and the medical team can see that this consent is off. Your training load and jump tests are still used if you share them.",
  },
  HealthMedical: {
    title: "Health & medical",
    what: "Injuries, return to play, the health screen in this onboarding, and (for under-18s) your height for the growth tracker. Clinical notes are seen only by the medical team.",
    ifNo: "Redline doesn't store health information about you. The head of performance and the medical team can see that this consent is off; the club's medical team can still treat you.",
  },
  ExternalSharing: {
    title: "Sharing outside the club",
    what: "Sharing your data with people outside the club, such as a national team or your agent.",
    ifNo: "Nothing leaves the club. This is off unless you switch it on.",
  },
  Research: {
    title: "Research",
    what: "Using your data, with your name removed, for sport-science research.",
    ifNo: "Your data isn't used for research. This is off unless you switch it on.",
  },
};

/** Who sees what (the same rules the API enforces). */
export const WHO_SEES: { role: string; sees: string }[] = [
  { role: "You", sees: "All of your own data, any time." },
  { role: "Coach", sees: "Your readiness status (ready, caution, flag or not available), availability, training load, your GPS totals, your position while a live session is on, the sessions you did (including that a session was individual rehab, never the injury) and your jump-test results. Words like \"wellness below usual\", never your answers, HRV numbers or anything medical." },
  { role: "Head of Performance", sees: "Your numbers, including wellness and HRV, your position while a live session is on, which of your consents are on, and your injury and return-to-play status. Not clinical notes or your health-screen answers." },
  { role: "Physio / medical", sees: "The same as the head of performance, plus clinical notes and your health-screen answers. Not the runs you keep for yourself. They have a duty of confidentiality." },
];

export const NOTICE = {
  who: "Durban Breakers FC (a fictional demo club) is responsible for your information. Questions go to the club's Information Officer at privacy@durbanbreakers.example (a demo address).",
  sources: "Most of it comes from you. Some comes from elsewhere: your GPS vest, test results and injuries entered by club staff, and academy records.",
  retention: "Kept while you're registered with the club, then deleted or anonymised within 12 months of leaving unless the law requires longer (demo policy).",
  why: "To plan training that suits you, to notice early when you're not your usual self, and to help the medical team look after you. Redline never predicts injuries: a flag is a reason for staff to talk to you.",
  optional: "Every choice below is optional, and you can change it later in My privacy. Saying no to one doesn't affect the others.",
  selection: "Your choices here will not affect selection.",
  where: "This demo stores data where it is hosted. A real deployment outside South Africa would need a legal basis for moving your data across the border (POPIA s72).",
  rights: "You can see your data, ask for corrections, object to how it's used, withdraw consent at any time (it takes effect at once), and complain to the Information Regulator (inforegulator.org.za).",
  minors: "You're under 18, so a parent or guardian must confirm before any health, wellness or performance data is collected. Your basic details (name, date of birth, position) come from your club registration, which your guardian signed. If you switch something off, that happens straight away.",
  guardianChanges: "To change your choices later, ask the club for a new link or contact the Information Officer. Switching something off takes effect at once.",
};
