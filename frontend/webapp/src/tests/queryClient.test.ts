import { describe, expect, it } from 'vitest';
import { DEFAULT_STALE_TIME_MS, queryClient } from '../queryClient';

describe('queryClient', () => {
  it('keeps fetched data fresh for 30 seconds by default', () => {
    expect(DEFAULT_STALE_TIME_MS).toBe(30_000);
    expect(queryClient.getDefaultOptions().queries?.staleTime).toBe(DEFAULT_STALE_TIME_MS);
  });

  it('serves data fetched less than 30 seconds ago from the cache', async () => {
    let calls = 0;
    const fetchProjects = async () => ++calls;

    await queryClient.fetchQuery({ queryKey: ['stale-time-test'], queryFn: fetchProjects });
    const second = await queryClient.fetchQuery({
      queryKey: ['stale-time-test'],
      queryFn: fetchProjects,
    });

    expect(second).toBe(1);
    expect(calls).toBe(1);
    queryClient.removeQueries({ queryKey: ['stale-time-test'] });
  });
});
