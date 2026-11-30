import { useMutation } from '@tanstack/react-query';
import { updateNegativeExample, type NegativeExample } from '../../../shared/api/axialCode.ts';

type Variables = {
  axialCodeId: string;
  /** null removes the example. */
  example: NegativeExample | null;
};

export function useUpdateNegativeExample(projectId: string, versionId: string) {
  return useMutation<void, Error, Variables>({
    mutationFn: ({ axialCodeId, example }) =>
      updateNegativeExample(projectId, versionId, axialCodeId, example),
  });
}
