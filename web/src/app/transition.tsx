import { useCallback, type MouseEvent, type ReactNode } from "react";
import { Link, useNavigate } from "react-router";

// One dot, one player, everywhere. Moving between screens uses the browser's View Transitions: the dot you clicked
// travels to where that player is on the next screen, while the page changes underneath it. Browsers without them, and
// people who ask for less motion, simply get the next page.

/** The longest the old screen may stay frozen while the next one gets ready. */
const READY_MS = 1200; // every page frame sets data-page, and everything still loading sets data-loading
const DOT = "player-dot";

export interface GoOptions {
  /** The player whose dot travels: elements marked data-dot="<id>" on both screens. */
  dot?: number;
  /** The dot's starting element, when several on this screen carry the same id. */
  from?: Element | null;
  /** Loads the next screen's code and data first, so it arrives whole. */
  prepare?: () => Promise<unknown>;
  replace?: boolean;
  /** Runs together with the move, e.g. storing a new sign-in, so the old screen never reacts to it. */
  before?: () => void;
}

const wait = (ms: number) => new Promise<void>((resolve) => setTimeout(resolve, ms));

async function until(found: () => boolean) {
  const deadline = performance.now() + READY_MS;
  while (!found() && performance.now() < deadline) await wait(15);
}

export function useGo() {
  const navigate = useNavigate();
  return useCallback(async (to: string, { dot, from, prepare, replace, before }: GoOptions = {}) => {
    const go = () => {
      before?.();
      void navigate(to, { replace: replace ?? false });
    };
    if (typeof document.startViewTransition !== "function" || window.matchMedia("(prefers-reduced-motion: reduce)").matches) {
      go();
      return;
    }
    if (prepare) await Promise.race([prepare().catch(() => undefined), wait(READY_MS)]);
    const mark = (element: Element | null | undefined) => {
      if (element instanceof HTMLElement || element instanceof SVGElement) element.style.setProperty("view-transition-name", DOT);
      return element;
    };
    const find = () => (dot === undefined ? null : document.querySelector(`[data-dot="${dot}"]`));
    const leaving = mark(from ?? find());
    const path = to.split(/[?#]/)[0]!;
    // Signing in replaces the whole page, and may stay on the same path ("/" is the landing page, then Today).
    const signedOutPage = before ? document.querySelector("[data-page]") : null;
    let arriving: Element | null | undefined;
    const transition = document.startViewTransition(async () => {
      go();
      await until(() => {
        const page = document.querySelector(`[data-page="${path}"]`);
        return page !== null && page !== signedOutPage && document.querySelector("[data-loading]") === null;
      });
      if (leaving instanceof HTMLElement) leaving.style.removeProperty("view-transition-name");
      arriving = mark(find());
    });
    await transition.finished.catch(() => undefined);
    if (arriving instanceof HTMLElement || arriving instanceof SVGElement) arriving.style.removeProperty("view-transition-name");
  }, [navigate]);
}

/** A link that moves through a transition. It is a real link: right-click, new tab and keyboard work as usual. */
export function Go({ to, options, className, children, onHover, ...rest }: {
  to: string; options?: GoOptions; className?: string; children: ReactNode; onHover?: () => void; "aria-current"?: "page"; "data-dot"?: number;
}) {
  const go = useGo();
  const onClick = (e: MouseEvent<HTMLAnchorElement>) => {
    if (e.defaultPrevented || e.button !== 0 || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey) return;
    e.preventDefault();
    const from = options?.dot === undefined ? null : e.currentTarget.querySelector(`[data-dot="${options.dot}"]`) ?? e.currentTarget.closest(`[data-dot="${options.dot}"]`);
    void go(to, { ...options, from });
  };
  return <Link to={to} className={className} onClick={onClick} onPointerEnter={onHover} onFocus={onHover} {...rest}>{children}</Link>;
}
