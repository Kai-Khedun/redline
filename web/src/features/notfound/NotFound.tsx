import { Link } from "react-router";

/** Any address the app doesn't know. */
export function NotFound() {
  return (
    <div className="flex min-h-[60vh] flex-col justify-center">
      <h1 className="display text-[clamp(5rem,20vw,15rem)] leading-[.8] font-extrabold uppercase">Offside</h1>
      <p className="mt-6 text-lg text-muted">There's no page here. It may have moved, or the link has a typo.</p>
      <Link to="/" className="mt-6 inline-flex min-h-12 w-fit items-center rounded-full bg-volt px-6 font-medium text-bg">Back to Today</Link>
    </div>
  );
}
