import { createContext, useContext } from 'react';

type AxialCodeExamplesContextValue = {
  /** Opens the example editor for the code with this display name in version A or B. */
  readonly openEditor: (snap: 'A' | 'B', codeName: string) => void;
};

const AxialCodeExamplesContext = createContext<AxialCodeExamplesContextValue | null>(null);

export const AxialCodeExamplesProvider = AxialCodeExamplesContext.Provider;

/** Returns null outside the provider, in which case example editing is not offered. */
export function useAxialCodeExamples() {
  return useContext(AxialCodeExamplesContext);
}
