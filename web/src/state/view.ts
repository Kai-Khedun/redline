import { create } from "zustand";
import { persist } from "zustand/middleware";

interface ViewState {
  /** False: everyday words. True: the same findings with their numbers, units and method names. */
  science: boolean;
  setScience: (science: boolean) => void;
}

/** How the app explains itself. Everyone starts in plain words; the choice is remembered on this device. */
export const useView = create<ViewState>()(persist((set) => ({ science: false, setScience: (science) => set({ science }) }), { name: "redline.view", version: 1 }));
