import { useMutation } from '@tanstack/react-query';
import {
  updateAxialCodeExamples,
  type AxialCodeExamplesUpdate,
} from '../../../shared/api/axialCode.ts';

type Variables = {
  axialCodeId: string;
  examples: AxialCodeExamplesUpdate;
};

export function useUpdateAxialCodeExamples(projectId: string, versionId: string) {
  return useMutation<void, Error, Variables>({
    mutationFn: ({ axialCodeId, examples }) =>
      updateAxialCodeExamples(projectId, versionId, axialCodeId, examples),
  });
}
