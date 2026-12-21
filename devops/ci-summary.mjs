import { appendFileSync, existsSync, readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

const [mode, reportPath] = process.argv.slice(2);
const TEST_SOURCE_ROOT = 'backend/tests/UserManagement.Api.Tests';

const formatOutcome = (outcome) => {
  switch ((outcome ?? '').toLowerCase()) {
    case 'success':
    case 'passed':
      return '✅ Passed';
    case 'failure':
    case 'failed':
      return '❌ Failed';
    case 'skipped':
    case 'notexecuted':
      return '⏭️ Skipped';
    case 'cancelled':
      return '🚫 Cancelled';
    default:
      return outcome ? `ℹ️ ${outcome}` : '—';
  }
};

const decodeXml = (value = '') =>
  value
    .replace(/&lt;/g, '<')
    .replace(/&gt;/g, '>')
    .replace(/&quot;/g, '"')
    .replace(/&apos;/g, "'")
    .replace(/&amp;/g, '&');

const getAttr = (tag, name) => {
  const match = new RegExp(`\\b${name}="([^"]*)"`).exec(tag);
  return match ? decodeXml(match[1]) : '';
};

const formatDurationMs = (trxDuration) => {
  // TRX duration format: HH:MM:SS.fffffff
  const match = /^(\d+):(\d+):(\d+(?:\.\d+)?)$/.exec(trxDuration ?? '');
  if (!match) return '—';
  const totalMs =
    Number(match[1]) * 3_600_000 +
    Number(match[2]) * 60_000 +
    Number(match[3]) * 1_000;
  return totalMs < 1_000 ? `${Math.round(totalMs)} ms` : `${(totalMs / 1_000).toFixed(2)} s`;
};

const formatSuiteName = (fullClass) => {
  const segments = fullClass.split('.').filter(Boolean);
  if (segments.length >= 2) {
    return `${segments[segments.length - 2]} / ${segments[segments.length - 1]}`;
  }
  return segments[0] || 'Tests';
};

const collectCsFiles = (dir) => {
  if (!existsSync(dir)) return [];
  const entries = readdirSync(dir, { withFileTypes: true });
  const dirs = entries
    .filter((e) => e.isDirectory() && e.name !== 'bin' && e.name !== 'obj')
    .map((e) => e.name)
    .sort((a, b) => a.localeCompare(b));
  const files = entries
    .filter((e) => e.isFile() && e.name.endsWith('.cs'))
    .map((e) => e.name)
    .sort((a, b) => a.localeCompare(b));

  const result = [];
  for (const d of dirs) {
    result.push(...collectCsFiles(join(dir, d)));
  }
  for (const f of files) {
    result.push(join(dir, f));
  }
  return result;
};

const loadSourceTestOrder = (rootDir) => {
  const order = new Map();
  let index = 0;

  for (const filePath of collectCsFiles(rootDir)) {
    const content = readFileSync(filePath, 'utf8');
    const nsMatch = /^\s*namespace\s+([\w.]+)/m.exec(content);
    const classMatch = /\bclass\s+(\w+)/.exec(content);
    if (!nsMatch || !classMatch) continue;

    const fullClass = `${nsMatch[1]}.${classMatch[1]}`;
    const testMethodRegex =
      /\[(?:Fact|Theory)\b[^\]]*\](?:\s*\[[^\]]*\])*\s*public\s+(?:async\s+)?(?:Task|void)\s+(\w+)\s*\(/g;
    for (const match of content.matchAll(testMethodRegex)) {
      const key = `${fullClass}.${match[1]}`;
      if (!order.has(key)) {
        order.set(key, index++);
      }
    }
  }

  return order;
};

const parseTrx = (xml, sourceOrder) => {
  const countersTag = /<Counters\b[^>]*\/?>/.exec(xml)?.[0] ?? '';
  const summary = {
    total: Number(getAttr(countersTag, 'total') || 0),
    passed: Number(getAttr(countersTag, 'passed') || 0),
    failed: Number(getAttr(countersTag, 'failed') || 0),
    skipped:
      Number(getAttr(countersTag, 'notExecuted') || 0) +
      Number(getAttr(countersTag, 'inconclusive') || 0),
  };

  // Map testId -> fullClass from <TestDefinitions><UnitTest>
  const classByTestId = new Map();
  const unitTestRegex = /<UnitTest\b[^>]*\bid="([^"]+)"[^>]*>([\s\S]*?)<\/UnitTest>/g;
  for (const match of xml.matchAll(unitTestRegex)) {
    const [, testId, body] = match;
    const testMethodTag = /<TestMethod\b[^>]*\/?>/.exec(body)?.[0] ?? '';
    const fullClass = getAttr(testMethodTag, 'className').split(',')[0].trim();
    if (fullClass) {
      classByTestId.set(testId, fullClass);
    }
  }

  // Parse each <UnitTestResult>
  const tests = [];
  const resultRegex = /<UnitTestResult\b([^>]*?)(?:\/>|>([\s\S]*?)<\/UnitTestResult>)/g;
  for (const match of xml.matchAll(resultRegex)) {
    const [, attrs, body = ''] = match;
    const testId = getAttr(attrs, 'testId');
    const rawName = getAttr(attrs, 'testName');
    const outcome = getAttr(attrs, 'outcome');
    const duration = getAttr(attrs, 'duration');

    const fullClass =
      classByTestId.get(testId) ||
      (rawName.includes('.') ? rawName.slice(0, rawName.lastIndexOf('.')) : 'Tests');
    const methodName = rawName.startsWith(`${fullClass}.`)
      ? rawName.slice(fullClass.length + 1)
      : rawName.split('.').pop() || rawName;
    const baseMethodName = methodName.split('(')[0];
    const suiteName = formatSuiteName(fullClass);
    const sourceIndex = sourceOrder.get(`${fullClass}.${baseMethodName}`) ?? Number.MAX_SAFE_INTEGER;

    const errorMessage = decodeXml(/<Message>([\s\S]*?)<\/Message>/.exec(body)?.[1] ?? '').trim();
    const stackTrace = decodeXml(/<StackTrace>([\s\S]*?)<\/StackTrace>/.exec(body)?.[1] ?? '').trim();

    tests.push({
      fullClass,
      suiteName,
      methodName,
      sourceIndex,
      outcome,
      duration: formatDurationMs(duration),
      errorMessage,
      stackTrace,
    });
  }

  tests.sort(
    (a, b) =>
      a.fullClass.localeCompare(b.fullClass) ||
      a.sourceIndex - b.sourceIndex ||
      a.methodName.localeCompare(b.methodName),
  );

  return { summary, tests };
};

const renderStepTable = (steps) => {
  const rows = steps.map(([label, outcome]) => `| ${label} | ${formatOutcome(outcome)} |`);
  return ['| Step | Status |', '| --- | --- |', ...rows].join('\n');
};

const buildFrontendSummary = () => {
  const lines = [
    '## Frontend (Angular 22) CI Summary',
    '',
    renderStepTable([
      ['Install (`npm ci`)', process.env.STEP_INSTALL],
      ['Typecheck (`tsc --noUnusedLocals`)', process.env.STEP_TYPECHECK],
      ['Production Build (`ng build`)', process.env.STEP_BUILD],
    ]),
    '',
  ];
  return lines.join('\n');
};

const buildBackendSummary = () => {
  const lines = [
    '## Backend (.NET 10) CI Summary',
    '',
    renderStepTable([
      ['Restore (`dotnet restore`)', process.env.STEP_RESTORE],
      ['Build & `IDE0005` Check (`dotnet build`)', process.env.STEP_BUILD],
      ['Tests (`dotnet test`)', process.env.STEP_TEST],
    ]),
    '',
  ];

  if (!reportPath || !existsSync(reportPath)) {
    lines.push('> ⚠️ No TRX test report found (build or restore may have failed before tests ran).', '');
    return lines.join('\n');
  }

  const xml = readFileSync(reportPath, 'utf8');
  const sourceOrder = loadSourceTestOrder(TEST_SOURCE_ROOT);
  const { summary, tests } = parseTrx(xml, sourceOrder);

  lines.push(
    `### Test Results: **${summary.passed}/${summary.total} passed** · ${summary.failed} failed · ${summary.skipped} skipped`,
    '',
  );

  const grouped = new Map();
  for (const test of tests) {
    if (!grouped.has(test.suiteName)) {
      grouped.set(test.suiteName, []);
    }
    grouped.get(test.suiteName).push(test);
  }

  for (const [suiteName, suiteTests] of grouped) {
    const suitePassed = suiteTests.filter((t) => t.outcome === 'Passed').length;
    lines.push(
      `#### ${suiteName} (${suitePassed}/${suiteTests.length})`,
      '',
      '| Status | Test | Duration |',
      '| :---: | --- | ---: |',
    );
    for (const t of suiteTests) {
      lines.push(`| ${formatOutcome(t.outcome)} | \`${t.methodName}\` | ${t.duration} |`);
    }
    lines.push('');
  }

  const failures = tests.filter((t) => t.outcome === 'Failed');
  if (failures.length > 0) {
    lines.push('### Failure Details', '');
    for (const f of failures) {
      lines.push(
        `<details>`,
        `<summary>❌ ${f.suiteName} · ${f.methodName}</summary>`,
        '',
        '```text',
        [f.errorMessage, f.stackTrace].filter(Boolean).join('\n\n'),
        '```',
        '</details>',
        '',
      );
    }
  }

  return lines.join('\n');
};

let markdown;
if (mode === 'frontend') {
  markdown = buildFrontendSummary();
} else if (mode === 'backend') {
  markdown = buildBackendSummary();
} else {
  console.error(`Unknown mode "${mode}". Expected "frontend" or "backend".`);
  process.exit(1);
}

if (process.env.GITHUB_STEP_SUMMARY) {
  appendFileSync(process.env.GITHUB_STEP_SUMMARY, `${markdown}\n`, 'utf8');
}
process.stdout.write(`${markdown}\n`);
