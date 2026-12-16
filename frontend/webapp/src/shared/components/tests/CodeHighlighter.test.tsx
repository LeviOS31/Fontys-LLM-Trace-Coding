import '@testing-library/jest-dom/vitest';
import { cleanup, render } from '@testing-library/react';
import { afterEach, describe, expect, it } from 'vitest';
import { CodeHighlighter } from '../CodeHighlighter';

afterEach(cleanup);

const tokens = (container: HTMLElement, type: string) =>
  container.querySelectorAll(`.token.${type}`);

describe('CodeHighlighter', () => {
  it('highlights JSON', () => {
    const { container } = render(
      <CodeHighlighter language="json">{'{"ok": true}'}</CodeHighlighter>
    );

    expect(tokens(container, 'property')).toHaveLength(1);
    expect(tokens(container, 'boolean')).toHaveLength(1);
  });

  it.each([
    ['python', 'def answer():\n    return 42'],
    ['py', 'def answer():\n    return 42'],
    ['js', 'function answer() { return 42; }'],
    ['ts', 'function answer(): number { return 42; }'],
    ['bash', 'if true; then echo hi; fi'],
    ['sql', 'SELECT name FROM projects'],
  ])('highlights %s, including its short name', (language, code) => {
    const { container } = render(<CodeHighlighter language={language}>{code}</CodeHighlighter>);

    expect(tokens(container, 'keyword').length).toBeGreaterThan(0);
  });

  it('keeps the code text unchanged', () => {
    const code = 'SELECT name FROM projects WHERE id = 42';
    const { container } = render(<CodeHighlighter language="sql">{code}</CodeHighlighter>);

    expect(container.querySelector('code')).toHaveTextContent(code);
  });
});
