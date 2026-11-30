import { useMutation } from '@tanstack/react-query';
import {
  updateNegativeExamples,
  type AxialCodeNegativeExampleUpdate,
} from '../../../shared/api/axialCode.ts';

export function useUpdateNegativeExamples(projectId: string, versionId: string) {
  return useMutation<void, Error, AxialCodeNegativeExampleUpdate[]>({
    mutationFn: (negativeExamples) =>
      updateNegativeExamples(projectId, versionId, negativeExamples),
  });
}
