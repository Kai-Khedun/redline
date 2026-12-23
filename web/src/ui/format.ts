const dateFormat = new Intl.DateTimeFormat("en-ZA", { weekday: "short", day: "numeric", month: "short", year: "numeric", timeZone: "UTC" });
const shortDate = new Intl.DateTimeFormat("en-ZA", { day: "numeric", month: "short", timeZone: "UTC" });

/** "Wed, 9 Dec 2026" from an ISO date (dates are calendar days, so format in UTC to avoid shifting). */
export const formatDate = (iso: string) => dateFormat.format(new Date(`${iso}T00:00:00Z`));
export const formatShortDate = (iso: string) => shortDate.format(new Date(`${iso}T00:00:00Z`));

/** Fixed decimals with a real minus sign; "—" for a missing value (never a fake 0). */
export function fmt(value: number | null | undefined, digits = 0): string {
  if (value === null || value === undefined || Number.isNaN(value)) return "—";
  const text = Math.abs(value).toFixed(digits);
  return value < 0 && Number(text) !== 0 ? `−${text}` : text;
}

export const signed = (value: number | null | undefined, digits = 1) =>
  value === null || value === undefined ? "—" : `${value > 0 ? "+" : ""}${fmt(value, digits)}`;

/** "MD-3" style labels from the API's codes. */
export const mdLabel = (code: string) => code.replace("-", "−");

/** "Sipho, Dylan and Pieter". */
export const list = (words: string[]) => (words.length < 2 ? words.join("") : `${words.slice(0, -1).join(", ")} and ${words.at(-1)}`);
