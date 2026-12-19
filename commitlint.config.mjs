// Política de commits de WorkSpaceManager: Conventional Commits + clave de Jira.
//   <tipo>(<ámbito>): <descripción> [WSM-<n>]
//   p. ej.  feat(booking): añadir logging estructurado con Serilog [WSM-20]
// El tipo decide la versión que calcula release-please:
//   feat -> MINOR, fix/perf -> PATCH, "!" o "BREAKING CHANGE:" -> MAJOR.
export default {
  extends: ['@commitlint/config-conventional'],
  plugins: [
    {
      rules: {
        'jira-key': ({ header }) => [
          /\[WSM-\d+\]/.test(header ?? ''),
          'el mensaje debe llevar la clave de Jira al final, p. ej. [WSM-12]',
        ],
      },
    },
  ],
  rules: {
    'jira-key': [2, 'always'],
    'scope-enum': [
      2,
      'always',
      ['booking', 'space', 'identity', 'audit', 'gateway', 'shared', 'webapp', 'mobile',
       'infra', 'docs', 'ci', 'repo', 'deps', 'release'],
    ],
    'subject-case': [0],
    'header-max-length': [2, 'always', 120],
  },
  // Commits que no escribe una persona: merges y PR de release-please
  ignores: [
    (msg) => /^Merge (pull request|branch)/.test(msg),
    (msg) => /^chore(\([^)]*\))?: release/.test(msg),
  ],
};
