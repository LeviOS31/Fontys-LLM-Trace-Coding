export type OutputSafetyReview = {
  status: 'reviewed' | 'unavailable';
  flagged: boolean;
  concerns: string[];
  message?: string | null;
};
