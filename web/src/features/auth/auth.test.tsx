import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import { isSignedIn, useSession } from "../../state/session";
import SignInPage from "./SignInPage";
import { useAuthOptions } from "./api";

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });

const meta = { clubName: "Durban Breakers FC", squadName: "First team", credits: ["All athletes are fictional."], hostingNotice: "Demo deployment." };
const demoOptions = {
  demoSignIn: true, publicDemo: false, minPasswordLength: 12,
  roles: [{ key: "HeadOfPerformance", label: "Head of Performance", sees: "Everything" }, { key: "Coach", label: "Coach", sees: "Status only" }, { key: "Athlete", label: "Athlete", sees: "Own data" }],
  athletes: [{ id: 13, name: "Thabo Mkhize", shirtNumber: 9 }],
};

/** A fetch stub that answers by path, and records what was sent. */
function stubApi(options: unknown, login: () => Response) {
  const calls: { path: string; init?: RequestInit }[] = [];
  vi.stubGlobal("fetch", vi.fn(async (path: string, init?: RequestInit) => {
    calls.push({ path, init });
    if (path === "/api/meta") return json(meta);
    if (path === "/api/auth/options") return json(options);
    if (path === "/opening-clip.json") return json(null, 404); // the picture behind the page is optional
    return login();
  }));
  return calls;
}

function renderAt(path: string) {
  render(
    <QueryClientProvider client={new QueryClient()}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/login" element={<SignInPage />} />
          <Route path="/" element={<p>Command Centre</p>} />
          <Route path="/me" element={<p>Athlete app</p>} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

afterEach(() => {
  vi.unstubAllGlobals();
  useSession.getState().signOut();
});

describe("session", () => {
  it("counts as signed in only while the token has not expired", () => {
    const now = Date.parse("2026-12-14T10:00:00Z");
    expect(isSignedIn({ token: null, expiresUtc: null }, now)).toBe(false);
    expect(isSignedIn({ token: "t", expiresUtc: "2026-12-14T11:00:00Z" }, now)).toBe(true);
    expect(isSignedIn({ token: "t", expiresUtc: "2026-12-14T09:59:00Z" }, now)).toBe(false);
  });
});

describe("sign-in page", () => {
  it("offers demo sign-in only when the server allows it", async () => {
    stubApi({ ...demoOptions, demoSignIn: false, roles: [], athletes: [] }, () => json({}, 500));
    renderAt("/login");
    expect(await screen.findByRole("button", { name: "Sign in" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Sign in as athlete" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /demo role/ })).not.toBeInTheDocument();
    expect(await screen.findByText("All athletes are fictional.")).toBeInTheDocument(); // credits on the sign-in page too
  });

  it("signs a staff member in with email and password and opens the Command Centre", async () => {
    const calls = stubApi(demoOptions, () => json({ accessToken: "a.b.c", expiresUtc: "2099-01-01T00:00:00Z", role: "Coach", athleteId: null, displayName: "Coach", isDemo: false }));
    renderAt("/login");
    await userEvent.click(await screen.findByRole("button", { name: "Use email and password" }));
    await userEvent.type(await screen.findByLabelText("Email"), "coach@durbanbreakers.example");
    await userEvent.type(screen.getByLabelText("Password"), "correct horse battery");
    await userEvent.click(screen.getByRole("button", { name: "Sign in" }));
    expect(await screen.findByText("Command Centre")).toBeInTheDocument();
    expect(useSession.getState()).toMatchObject({ token: "a.b.c", role: "Coach" });
    const login = calls.find((c) => c.path === "/api/auth/login");
    expect(JSON.parse(String(login?.init?.body))).toEqual({ email: "coach@durbanbreakers.example", password: "correct horse battery" });
  });

  it("shows the server's message when the password is wrong", async () => {
    stubApi(demoOptions, () => json({ title: "Sign-in failed", detail: "The email or password is wrong." }, 401));
    renderAt("/login");
    await userEvent.click(await screen.findByRole("button", { name: "Use email and password" }));
    await userEvent.type(await screen.findByLabelText("Email"), "coach@durbanbreakers.example");
    await userEvent.type(screen.getByLabelText("Password"), "not the password");
    await userEvent.click(screen.getByRole("button", { name: "Sign in" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("The email or password is wrong.");
    expect(useSession.getState().token).toBeNull();
  });

  it("a demo athlete sign-in opens the athlete app", async () => {
    stubApi(demoOptions, () => json({ accessToken: "x.y.z", expiresUtc: "2099-01-01T00:00:00Z", role: "Athlete", athleteId: 13, displayName: "Thabo Mkhize", isDemo: true }));
    renderAt("/login");
    await userEvent.click(await screen.findByRole("button", { name: "Sign in as athlete" }));
    expect(await screen.findByText("Athlete app")).toBeInTheDocument();
    expect(useSession.getState()).toMatchObject({ role: "Athlete", athleteId: 13, isDemo: true });
  });
});

describe("sign-in options that can't be loaded", () => {
  /** The layout: it waits for the options, then shows its parts whether they came or not. */
  function Outer() {
    return useAuthOptions().isPending ? <p>Loading</p> : <Inner />;
  }
  /** A part of the layout that needs the options too. */
  function Inner() {
    return <p>{useAuthOptions().isError ? "Shown without options" : "Shown"}</p>;
  }

  it("asks once and shows the page, instead of asking for ever", async () => {
    const ask = vi.fn(async () => json({ title: "Not found" }, 404));
    vi.stubGlobal("fetch", ask);
    render(<QueryClientProvider client={new QueryClient()}><Outer /></QueryClientProvider>);
    expect(await screen.findByText("Shown without options")).toBeInTheDocument();
    await new Promise((resolve) => setTimeout(resolve, 100)); // long enough for a loop to go round several times
    expect(ask).toHaveBeenCalledTimes(1);
    expect(screen.getByText("Shown without options")).toBeInTheDocument();
  });
});
