import '@testing-library/jest-dom/vitest';
import { Theme } from '@radix-ui/themes';
import { cleanup, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import OutputSafetyNotice from '../OutputSafetyNotice';

afterEach(cleanup);

describe('OutputSafetyNotice', () => {
  it('does not present a clean automated check as a guarantee', () => {
    render(
      <Theme>
        <OutputSafetyNotice review={{ status: 'reviewed', flagged: false, concerns: [] }} />
      </Theme>
    );

    expect(screen.getByText('No concerns detected by automated review')).toBeInTheDocument();
    expect(screen.getByText(/not a guarantee that the output is safe/i)).toBeInTheDocument();
  });
});
