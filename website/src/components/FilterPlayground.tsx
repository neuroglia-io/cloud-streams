import { useMemo, useState } from 'react';

/*
 * A playground for subscription filters: a subset of CloudEvents SQL, evaluated in the browser against a sample of
 * events, with the semantics Cloud Streams implements: attributes and extensions by name, AND, OR and XOR sharing one
 * precedence and grouping to the right, NOT, comparisons, LIKE, IN, EXISTS and a few functions. Addressing an
 * attribute the event lacks is an error, and an event only passes if the expression evaluates to true without error.
 */

type Value = string | number | boolean;
type CloudEvent = Record<string, Value>;

const EVENTS: CloudEvent[] = [
  { id: 'a1', source: 'https://orders.example.com', type: 'order.placed', subject: 'order-42', region: 'eu', sequence: '1' },
  { id: 'a2', source: 'https://orders.example.com', type: 'order.shipped', subject: 'order-42', region: 'eu', sequence: '2' },
  { id: 'b1', source: 'https://iot.example.com', type: 'sensor.reading', subject: 'thermostat-7' },
  { id: 'c1', source: 'https://payments.example.com', type: 'payment.captured', subject: 'order-42', region: 'eu' },
  { id: 'a3', source: 'https://orders.example.com', type: 'order.placed', subject: 'order-43', region: 'us', sequence: '3' },
  { id: 'c2', source: 'https://payments.example.com', type: 'payment.failed', subject: 'order-43', region: 'us' },
  { id: 'b2', source: 'https://iot.example.com', type: 'sensor.alert', subject: 'thermostat-7', region: 'uk' },
  { id: 'a4', source: 'https://orders.example.com', type: 'order.cancelled', region: 'uk', sequence: '4' },
].map((e) => ({ specversion: '1.0', ...e }));

const PRESETS = [
  { label: 'Orders', sql: "type LIKE 'order.%'" },
  { label: 'Orders in Europe', sql: "type LIKE 'order.%' AND (NOT EXISTS region OR region IN ('eu', 'uk'))" },
  { label: 'Failures and alerts', sql: "type IN ('payment.failed', 'sensor.alert')" },
  { label: 'One order', sql: "subject = 'order-42'" },
  { label: 'Later sequence', sql: 'sequence > 2' },
];

// ---------------------------------------------------------------------------------------------------- lexing

type Token =
  | { kind: 'string'; value: string; at: number }
  | { kind: 'number'; value: number; at: number }
  | { kind: 'word'; value: string; at: number }
  | { kind: 'op'; value: string; at: number }
  | { kind: 'end'; at: number };

class SqlError extends Error {}

const lex = (input: string): Token[] => {
  const tokens: Token[] = [];
  let i = 0;
  while (i < input.length) {
    const c = input[i];
    if (/\s/.test(c)) { i++; continue; }
    if (c === "'" || c === '"') {
      let value = '';
      const start = i++;
      for (;;) {
        if (i >= input.length) throw new SqlError(`Unterminated string at ${start + 1}`);
        if (input[i] === c && input[i + 1] === c) { value += c; i += 2; continue; }
        if (input[i] === c) { i++; break; }
        value += input[i++];
      }
      tokens.push({ kind: 'string', value, at: start });
      continue;
    }
    if (/[0-9]/.test(c)) {
      const start = i;
      while (/[0-9]/.test(input[i] ?? '')) i++;
      tokens.push({ kind: 'number', value: Number(input.slice(start, i)), at: start });
      continue;
    }
    if (/[a-z_]/i.test(c)) {
      const start = i;
      while (/[a-z0-9_]/i.test(input[i] ?? '')) i++;
      tokens.push({ kind: 'word', value: input.slice(start, i), at: start });
      continue;
    }
    const two = input.slice(i, i + 2);
    if (['!=', '<>', '<=', '>='].includes(two)) { tokens.push({ kind: 'op', value: two, at: i }); i += 2; continue; }
    if ('=<>(),+-*/%'.includes(c)) { tokens.push({ kind: 'op', value: c, at: i }); i++; continue; }
    throw new SqlError(`Unexpected character '${c}' at ${i + 1}`);
  }
  tokens.push({ kind: 'end', at: input.length });
  return tokens;
};

// ---------------------------------------------------------------------------------------------------- parsing

type Node =
  | { kind: 'literal'; value: Value }
  | { kind: 'attribute'; name: string }
  | { kind: 'exists'; name: string }
  | { kind: 'not'; operand: Node }
  | { kind: 'negate'; operand: Node }
  | { kind: 'logical'; op: 'AND' | 'OR' | 'XOR'; left: Node; right: Node }
  | { kind: 'compare'; op: string; left: Node; right: Node }
  | { kind: 'arithmetic'; op: string; left: Node; right: Node }
  | { kind: 'like'; operand: Node; pattern: string; negated: boolean }
  | { kind: 'in'; operand: Node; set: Node[]; negated: boolean }
  | { kind: 'call'; name: string; args: Node[] };

const FUNCTIONS: Record<string, (...args: Value[]) => Value> = {
  LOWER: (s) => toText(s).toLowerCase(),
  UPPER: (s) => toText(s).toUpperCase(),
  LENGTH: (s) => toText(s).length,
  TRIM: (s) => toText(s).trim(),
  CONCAT: (...args) => args.map(toText).join(''),
  ABS: (n) => Math.abs(toInteger(n)),
};

const parse = (input: string): Node => {
  const tokens = lex(input);
  let p = 0;
  const peek = () => tokens[p];
  const isWord = (word: string, t = peek()) => t.kind === 'word' && t.value.toUpperCase() === word;
  const isOp = (op: string, t = peek()) => t.kind === 'op' && t.value === op;
  const fail = (expected: string): never => {
    const t = peek();
    throw new SqlError(t.kind === 'end' ? `Expected ${expected} at the end` : `Expected ${expected} at ${t.at + 1}`);
  };
  const expectOp = (op: string) => (isOp(op) ? p++ : fail(`'${op}'`));

  // AND, OR and XOR share one precedence, and group to the right
  const expression = (): Node => {
    const left = comparison();
    const t = peek();
    if (t.kind === 'word' && ['AND', 'OR', 'XOR'].includes(t.value.toUpperCase())) {
      p++;
      return { kind: 'logical', op: t.value.toUpperCase() as 'AND' | 'OR' | 'XOR', left, right: expression() };
    }
    return left;
  };

  const comparison = (): Node => {
    const left = additive();
    let negated = false;
    if (isWord('NOT') && (isWord('LIKE', tokens[p + 1]) || isWord('IN', tokens[p + 1]))) { p++; negated = true; }
    if (isWord('LIKE')) {
      p++;
      const t = peek();
      if (t.kind !== 'string') return fail('a pattern');
      p++;
      return { kind: 'like', operand: left, pattern: (t as { value: string }).value, negated };
    }
    if (isWord('IN')) {
      p++;
      expectOp('(');
      const set = [additive()];
      while (isOp(',')) { p++; set.push(additive()); }
      expectOp(')');
      return { kind: 'in', operand: left, set, negated };
    }
    const t = peek();
    if (t.kind === 'op' && ['=', '!=', '<>', '<', '<=', '>', '>='].includes(t.value)) {
      p++;
      return { kind: 'compare', op: t.value, left, right: additive() };
    }
    return left;
  };

  const additive = (): Node => {
    let left = multiplicative();
    while (isOp('+') || isOp('-')) {
      const op = (tokens[p++] as { value: string }).value;
      left = { kind: 'arithmetic', op, left, right: multiplicative() };
    }
    return left;
  };

  const multiplicative = (): Node => {
    let left = unary();
    while (isOp('*') || isOp('/') || isOp('%')) {
      const op = (tokens[p++] as { value: string }).value;
      left = { kind: 'arithmetic', op, left, right: unary() };
    }
    return left;
  };

  const unary = (): Node => {
    if (isWord('NOT')) { p++; return { kind: 'not', operand: unary() }; }
    if (isOp('-')) { p++; return { kind: 'negate', operand: unary() }; }
    return primary();
  };

  const primary = (): Node => {
    const t = peek();
    if (t.kind === 'string' || t.kind === 'number') { p++; return { kind: 'literal', value: t.value }; }
    if (isOp('(')) {
      p++;
      const inner = expression();
      expectOp(')');
      return inner;
    }
    if (t.kind === 'word') {
      p++;
      const upper = t.value.toUpperCase();
      if (upper === 'TRUE' || upper === 'FALSE') return { kind: 'literal', value: upper === 'TRUE' };
      if (upper === 'EXISTS') {
        const name = peek();
        if (name.kind !== 'word') return fail('an attribute name');
        p++;
        return { kind: 'exists', name: (name as { value: string }).value.toLowerCase() };
      }
      if (isOp('(')) {
        p++;
        if (!FUNCTIONS[upper]) throw new SqlError(`Unknown function ${t.value} at ${t.at + 1}`);
        const args: Node[] = [];
        if (!isOp(')')) {
          args.push(expression());
          while (isOp(',')) { p++; args.push(expression()); }
        }
        expectOp(')');
        return { kind: 'call', name: upper, args };
      }
      return { kind: 'attribute', name: t.value.toLowerCase() };
    }
    return fail('a value');
  };

  const tree = expression();
  if (peek().kind !== 'end') fail('AND, OR or XOR');
  return tree;
};

// ---------------------------------------------------------------------------------------------------- evaluation

const toText = (v: Value): string => (typeof v === 'boolean' ? (v ? 'true' : 'false') : String(v));

const toInteger = (v: Value): number => {
  if (typeof v === 'number') return v;
  if (typeof v === 'boolean') return v ? 1 : 0;
  if (/^[+-]?\d+$/.test(v.trim())) return Number(v);
  throw new SqlError(`'${v}' is not an integer`);
};

const toBoolean = (v: Value): boolean => {
  if (typeof v === 'boolean') return v;
  if (typeof v === 'string' && /^(true|false)$/i.test(v)) return v.toLowerCase() === 'true';
  throw new SqlError(`'${toText(v)}' is not a boolean`);
};

const likeToRegex = (pattern: string) =>
  new RegExp('^' + pattern.replace(/\\(.)|([%_])|([.*+?^${}()|[\]\\])/g, (_, escaped, wildcard, special) =>
    escaped !== undefined ? escaped.replace(/[.*+?^${}()|[\]\\]/g, '\\$&') : wildcard === '%' ? '[\\s\\S]*' : wildcard === '_' ? '[\\s\\S]' : '\\' + special) + '$');

const equal = (a: Value, b: Value): boolean => {
  if (typeof a === 'number' || typeof b === 'number') return toInteger(a) === toInteger(b);
  if (typeof a === 'boolean' || typeof b === 'boolean') return toBoolean(a) === toBoolean(b);
  return a === b;
};

const evaluate = (node: Node, event: CloudEvent): Value => {
  switch (node.kind) {
    case 'literal': return node.value;
    case 'attribute':
      if (!(node.name in event)) throw new SqlError(`The event has no '${node.name}' attribute`);
      return event[node.name];
    case 'exists': return node.name in event;
    case 'not': return !toBoolean(evaluate(node.operand, event));
    case 'negate': return -toInteger(evaluate(node.operand, event));
    case 'logical': {
      const left = toBoolean(evaluate(node.left, event));
      if (node.op === 'AND' && !left) return false;
      if (node.op === 'OR' && left) return true;
      const right = toBoolean(evaluate(node.right, event));
      return node.op === 'XOR' ? left !== right : right;
    }
    case 'compare': {
      const left = evaluate(node.left, event);
      const right = evaluate(node.right, event);
      if (node.op === '=') return equal(left, right);
      if (node.op === '!=' || node.op === '<>') return !equal(left, right);
      const [a, b] = [toInteger(left), toInteger(right)];
      return node.op === '<' ? a < b : node.op === '<=' ? a <= b : node.op === '>' ? a > b : a >= b;
    }
    case 'arithmetic': {
      const [a, b] = [toInteger(evaluate(node.left, event)), toInteger(evaluate(node.right, event))];
      if ((node.op === '/' || node.op === '%') && b === 0) throw new SqlError('Division by zero');
      return node.op === '+' ? a + b : node.op === '-' ? a - b : node.op === '*' ? a * b : node.op === '/' ? Math.trunc(a / b) : a % b;
    }
    case 'like': {
      const matched = likeToRegex(node.pattern).test(toText(evaluate(node.operand, event)));
      return node.negated ? !matched : matched;
    }
    case 'in': {
      const value = evaluate(node.operand, event);
      const found = node.set.some((item) => equal(value, evaluate(item, event)));
      return node.negated ? !found : found;
    }
    case 'call': return FUNCTIONS[node.name](...node.args.map((a) => evaluate(a, event)));
  }
};

type Outcome = { passes: boolean; error?: string };

const run = (tree: Node, event: CloudEvent): Outcome => {
  try {
    const value = evaluate(tree, event);
    if (typeof value !== 'boolean') return { passes: false, error: 'The expression is not a condition' };
    return { passes: value };
  } catch (e) {
    return { passes: false, error: e instanceof Error ? e.message : String(e) };
  }
};

// ---------------------------------------------------------------------------------------------------- component

const shortSource = (source: Value) => toText(source).replace(/^https:\/\//, '');

export default function FilterPlayground({ filtersHref }: { filtersHref: string }) {
  const [sql, setSql] = useState(PRESETS[1].sql);

  const { outcomes, parseError } = useMemo(() => {
    if (!sql.trim()) return { outcomes: EVENTS.map(() => ({ passes: true })), parseError: undefined };
    try {
      const tree = parse(sql);
      return { outcomes: EVENTS.map((e) => run(tree, e)), parseError: undefined };
    } catch (e) {
      return { outcomes: undefined, parseError: e instanceof Error ? e.message : String(e) };
    }
  }, [sql]);

  const delivered = outcomes?.filter((o) => o.passes).length ?? 0;

  return (
    <div className="grid gap-6 lg:grid-cols-[minmax(0,5fr)_minmax(0,7fr)]">
      <div className="flex flex-col gap-4">
        <label className="flex flex-col gap-2">
          <span className="text-sm font-medium">Filter, in CloudEvents SQL</span>
          <textarea
            className="textarea textarea-bordered min-h-28 w-full resize-y bg-base-200 font-mono text-sm leading-relaxed"
            value={sql}
            spellCheck={false}
            onChange={(e) => setSql(e.target.value)}
            aria-describedby="playground-status"
            aria-invalid={parseError ? true : undefined}
          />
        </label>
        <div className="flex flex-wrap gap-2" role="group" aria-label="Example filters">
          {PRESETS.map((preset) => (
            <button
              key={preset.label}
              type="button"
              className={`btn btn-sm ${sql === preset.sql ? 'btn-primary' : 'btn-outline border-base-300'}`}
              aria-pressed={sql === preset.sql}
              onClick={() => setSql(preset.sql)}
            >
              {preset.label}
            </button>
          ))}
        </div>
        <p id="playground-status" className="text-sm" aria-live="polite">
          {parseError ? (
            <span className="text-error">{parseError}. The subscription would be refused when admitted.</span>
          ) : (
            <span>
              <strong className="font-display text-2xl text-primary">{delivered}</strong> of {EVENTS.length} events delivered
            </span>
          )}
        </p>
        <p className="text-xs text-base-content/60">
          This runs a subset of CloudEvents SQL in your browser. Cloud Streams implements all of version 1.0 and passes
          its conformance tests: see <a className="link" href={filtersHref}>Filters</a>.
        </p>
      </div>

      <ul className="grid gap-2" aria-label="Sample events">
        {EVENTS.map((event, i) => {
          const outcome = outcomes?.[i];
          const passes = outcome?.passes ?? false;
          return (
            <li
              key={toText(event.id)}
              className={`rounded-lg border px-3.5 py-2.5 font-mono text-xs transition-colors duration-200 ${
                passes ? 'border-primary/60 bg-primary/10' : 'border-base-300 bg-base-200/50 opacity-60'
              }`}
            >
              <div className="flex flex-wrap items-baseline gap-x-3 gap-y-1">
                <span className={`font-semibold ${passes ? 'text-primary' : ''}`}>{toText(event.type)}</span>
                <span className="text-base-content/70">{shortSource(event.source)}</span>
                {'subject' in event && <span className="text-base-content/70">subject {toText(event.subject)}</span>}
                {'region' in event && <span className="text-base-content/70">region {toText(event.region)}</span>}
                {'sequence' in event && <span className="text-base-content/70">sequence {toText(event.sequence)}</span>}
                <span className={`ml-auto font-sans text-[11px] font-medium ${passes ? 'text-primary' : 'text-base-content/60'}`}>
                  {outcomes === undefined ? '' : passes ? 'Delivered' : outcome?.error ? 'Error' : 'Filtered out'}
                </span>
              </div>
              {outcome?.error && <div className="mt-1 font-sans text-[11px] text-error">{outcome.error}</div>}
            </li>
          );
        })}
      </ul>
    </div>
  );
}
