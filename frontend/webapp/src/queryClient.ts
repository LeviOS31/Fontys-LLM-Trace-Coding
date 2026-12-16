import { QueryClient } from '@tanstack/react-query';

/**
 * Data fetched in the last 30 seconds is shown straight from the cache instead of being fetched again, so
 * moving between pages does not repeat every request. Changes made in the app still show at once, because
 * every mutation invalidates or updates the queries it affects.
 */
export const DEFAULT_STALE_TIME_MS = 30 * 1000;

export const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: DEFAULT_STALE_TIME_MS,
    },
  },
});
