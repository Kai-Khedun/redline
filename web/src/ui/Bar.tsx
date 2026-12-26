/**
 * A filled bar that glides to its new length. The fill is full size and slides in from the left inside a clipped track:
 * sliding is work for the graphics chip, while changing a width makes the browser lay out the whole page every frame.
 */
export function Bar({ share, colour, durationMs = 300 }: { share: number; colour: string; durationMs?: number }) {
  const percent = Math.max(0, Math.min(1, share)) * 100;
  return (
    <span className="block h-1.5 overflow-hidden rounded-full bg-white/10" aria-hidden="true">
      <span className="block h-full rounded-full transition-transform" style={{ transform: `translateX(${percent - 100}%)`, background: colour, transitionDuration: `${durationMs}ms` }} />
    </span>
  );
}
