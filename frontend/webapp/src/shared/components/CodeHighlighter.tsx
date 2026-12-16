import { PrismLight } from 'react-syntax-highlighter';
import bash from 'react-syntax-highlighter/dist/esm/languages/prism/bash';
import csharp from 'react-syntax-highlighter/dist/esm/languages/prism/csharp';
import css from 'react-syntax-highlighter/dist/esm/languages/prism/css';
import java from 'react-syntax-highlighter/dist/esm/languages/prism/java';
import javascript from 'react-syntax-highlighter/dist/esm/languages/prism/javascript';
import json from 'react-syntax-highlighter/dist/esm/languages/prism/json';
import jsx from 'react-syntax-highlighter/dist/esm/languages/prism/jsx';
import markdown from 'react-syntax-highlighter/dist/esm/languages/prism/markdown';
import markup from 'react-syntax-highlighter/dist/esm/languages/prism/markup';
import python from 'react-syntax-highlighter/dist/esm/languages/prism/python';
import sql from 'react-syntax-highlighter/dist/esm/languages/prism/sql';
import tsx from 'react-syntax-highlighter/dist/esm/languages/prism/tsx';
import typescript from 'react-syntax-highlighter/dist/esm/languages/prism/typescript';
import yaml from 'react-syntax-highlighter/dist/esm/languages/prism/yaml';

/**
 * The languages that can be highlighted, by every name a code block may use for them.
 * The full Prism build bundles every language Prism knows (about 600 KB); the light build only has the ones
 * registered here. A code block in any other language is still shown, just without colours.
 */
const HIGHLIGHTED_LANGUAGES = {
  bash: bash,
  sh: bash,
  shell: bash,
  csharp: csharp,
  cs: csharp,
  css: css,
  java: java,
  javascript: javascript,
  js: javascript,
  json: json,
  jsx: jsx,
  markdown: markdown,
  md: markdown,
  html: markup,
  xml: markup,
  svg: markup,
  markup: markup,
  python: python,
  py: python,
  sql: sql,
  tsx: tsx,
  typescript: typescript,
  ts: typescript,
  yaml: yaml,
  yml: yaml,
};

for (const [name, language] of Object.entries(HIGHLIGHTED_LANGUAGES)) {
  PrismLight.registerLanguage(name, language);
}

/** Syntax highlighter with only the languages above, used everywhere the app shows code or JSON. */
export const CodeHighlighter = PrismLight;
