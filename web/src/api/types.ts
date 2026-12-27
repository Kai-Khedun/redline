import type { components } from "./schema";

// Friendly names for the generated API contract (src/api/schema.d.ts is generated: npm run gen:api).
type S = components["schemas"];
export type Meta = S["MetaDto"];
export type AuthOptions = S["AuthOptionsDto"];
export type MetricInfo = S["MetricInfoDto"];
export type SquadOverview = S["SquadOverviewDto"];
export type ConstellationPlayer = S["ConstellationPlayerDto"];
export type BriefItem = S["BriefItemDto"];
export type MicrocycleDay = S["MicrocycleDayDto"];
export type AthleteSummary = S["AthleteSummaryDto"];
export type DomainSignal = S["DomainSignalDto"];
export type ReadinessIndex = S["ReadinessIndexDto"];
export type WaterfallStep = S["WaterfallStepDto"];
export type UsualLines = S["UsualLinesDto"];
export type UsualLine = S["UsualLineDto"];
export type UsualPoint = S["UsualPointDto"];
export type LoadView = S["LoadViewDto"];
export type Acwr = S["AcwrDto"];
export type WellnessView = S["WellnessViewDto"];
export type HrvView = S["HrvViewDto"];
export type CmjView = S["CmjViewDto"];
export type MedicalView = S["MedicalViewDto"];
export type GrowthView = S["GrowthViewDto"];
export type PulseReplay = S["PulseReplayDto"];
export type PulseManifest = S["PulseManifestDto"];
export type PulsePlayer = S["PulsePlayerDto"];
export type PulseEvent = S["PulseEventDto"];
export type PulseMoment = S["PulseMomentDto"];
export type PulseThresholds = S["PulseThresholdsDto"];
export type PulseSummary = S["PulseSummaryDto"];
export type PulseHeatmap = S["PulseHeatmapDto"];
export type PlannerSetup = S["PlannerSetupDto"];
export type PlannerTemplate = S["PlannerTemplateDto"];
export type PlannerAthlete = S["PlannerAthleteDto"];
export type PlannerRequest = S["PlannerRequestDto"];
export type PlannerResponse = S["PlannerResponseDto"];
export type AthleteProjection = S["AthleteProjectionDto"];
export type ProjectedDay = S["ProjectedDayDto"];
export type PlanSuggestion = S["PlanSuggestionDto"];
export type Onboarding = S["OnboardingDto"];
export type ConsentChoice = S["ConsentChoiceDto"];
export type Baseline = S["BaselineDto"];
export type MintCard = S["MintCardDto"];
export type CardQuality = S["CardQualityDto"];
export type GuardianView = S["GuardianViewDto"];
export type TrackerRow = S["TrackerRowDto"];
export type InviteLink = S["InviteLinkDto"];
export type HealthScreenView = S["HealthScreenViewDto"];
export type HealthAnswer = S["HealthAnswerDto"];
export type Me = S["MeDto"];
export type CheckInAnswers = S["CheckInDto"];
export type SessionToRate = S["SessionToRateDto"];
export type MyWeek = S["MyWeekDto"];
export type MyDay = S["MyDayDto"];
export type ConsentCentre = S["ConsentCentreDto"];
export type ConsentHistory = S["ConsentHistoryDto"];
export type RtpBoard = S["RtpBoardDto"];
export type RtpCard = S["RtpCardDto"];
export type RtpCriterionLive = S["RtpCriterionLiveDto"];
export type RtpStageInfo = S["RtpStageDto"];
export type ChronicPoint = S["ChronicPointDto"];
export type RosterImportReport = S["RosterImportReportDto"];
export type Thresholds = S["ThresholdsDto"];
export type Threshold = S["ThresholdDto"];
export type DataTrust = S["DataTrustDto"];
export type AthleteTrust = S["AthleteTrustDto"];
export type TrustShare = S["TrustShareDto"];
export type WeeklyReport = S["WeeklyReportDto"];
export type ReportPlayer = S["ReportPlayerDto"];
export type ReportDay = S["ReportDayDto"];
export type ReportRtp = S["ReportRtpDto"];
export type MyRtp = S["MyRtpDto"];
export type Run = S["RunDto"];
export type RunSummary = S["RunSummaryDto"];
export type VestDesk = S["VestDeskDto"];
export type VestPlayer = S["VestPlayerDto"];
export type VestSession = S["VestSessionDto"];
export type VestTotals = S["VestTotalsDto"];
/** `key` is the screen's own: a recording that can't be used has no id. */
export type VestRow = S["VestRowDto"] & { key: string };
export type VestSave = S["VestSaveDto"];
export type VestSaved = S["VestSavedDto"];
export type Tracker = S["TrackerDto"];
export type TrackerKey = S["TrackerKeyDto"];
export type LiveSession = S["LiveSessionDto"];
export type LiveInvite = S["LiveInviteDto"];
/** Sent by the live hub (SignalR), so it isn't in the generated contract. Mirrors LiveRunnerDto. */
export interface LiveRunner {
  id: number; name: string; colour: number; x: number; y: number; accuracyM: number | null; kmh: number | null; distanceM: number; fastestKmh: number | null; elapsedS: number; isTest: boolean;
  /** The connection dropped: the dot waits where it was. */
  signalLost: boolean;
  /** The number to draw on the dot. Only vests and trackers have one. */
  number: number | null;
}
/** What a phone gets when it joins. The key lets it carry on as the same runner after its connection drops. */
export interface LiveJoined { runner: LiveRunner; resumeKey: string }
