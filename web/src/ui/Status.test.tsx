import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { STATUS, StatusBadge } from "./Status";

describe("StatusBadge", () => {
  it.each(Object.entries(STATUS))("shows a shape and a text label for %s, never colour alone", (key, meta) => {
    render(<StatusBadge status={key} />);
    expect(screen.getByText(meta.label)).toBeInTheDocument();
    expect(screen.getByText(meta.glyph)).toBeInTheDocument();
  });

  it("falls back to the neutral 'No status today' for an unknown status", () => {
    render(<StatusBadge status="Mystery" />);
    expect(screen.getByText("No status today")).toBeInTheDocument();
  });
});
