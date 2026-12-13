import { EmptyState } from "../../ui/Panel";

export function ComingSoon({ title, phase }: { title: string; phase: number }) {
  return (
    <div className="mx-auto max-w-2xl">
      <h1 className="display mb-4 text-4xl uppercase">{title}</h1>
      <EmptyState title={`Arrives in phase ${phase}`}>This part of Redline is built later in the plan (brief §12).</EmptyState>
    </div>
  );
}
