import type { components } from "./schema";

// Friendly names for the generated API contract (src/api/schema.d.ts is generated: npm run gen:api).
type S = components["schemas"];
export type Meta = S["MetaDto"];
export type MetricInfo = S["MetricInfoDto"];
export type SquadOverview = S["SquadOverviewDto"];
export type ConstellationPlayer = S["ConstellationPlayerDto"];
export type BriefItem = S["BriefItemDto"];
export type MicrocycleDay = S["MicrocycleDayDto"];
export type AthleteSummary = S["AthleteSummaryDto"];
export type DomainSignal = S["DomainSignalDto"];
export type ReadinessIndex = S["ReadinessIndexDto"];
export type WaterfallStep = S["WaterfallStepDto"];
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
export type PulseThresholds = S["PulseThresholdsDto"];
export type PulseSummary = S["PulseSummaryDto"];
export type PulseHeatmap = S["PulseHeatmapDto"];
