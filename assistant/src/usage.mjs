// Usage ledger: per-session events live in the session JSONL; this file keeps the
// cross-session totals used by /v1/usage and the health summary.
// Accounting only: `quota.mode = none` (the current default) must never block a turn.
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname } from 'node:path';

export const QUOTA_MODES = ['none', 'session', 'daily'];
export const LEDGER_VERSION = 1;

const emptyBucket = () => ({ in: 0, out: 0, cacheHit: 0, cacheMiss: 0, turns: 0, credit: 0 });

function add(bucket, entry) {
  bucket.in += entry.in ?? 0;
  bucket.out += entry.out ?? 0;
  bucket.cacheHit += entry.cacheHit ?? 0;
  bucket.cacheMiss += entry.cacheMiss ?? 0;
  bucket.credit += entry.credit ?? 0;
  bucket.turns += 1;
  return bucket;
}

/**
 * credit is an integer micro-credit: (in/1000*inRate + out/1000*outRate) * multiplier * 1e6.
 * With the default all-zero pricing it is always 0 (metering disabled, interface reserved).
 */
export function computeCredit({ in: input = 0, out: output = 0 }, pricing = {}) {
  const inRate = Number(pricing?.inRate) || 0;
  const outRate = Number(pricing?.outRate) || 0;
  const multiplier = Number(pricing?.multiplier) > 0 ? Number(pricing.multiplier) : 1;
  const value = ((input / 1000) * inRate + (output / 1000) * outRate) * multiplier;
  return Math.round(value * 1e6);
}

/** True only when the ledger can actually stop a turn. `none` is metering-only. */
export function quotaEnforcement(config) {
  const quota = config?.quota ?? {};
  const mode = QUOTA_MODES.includes(quota.mode) ? quota.mode : 'none';
  const limit = Number(quota.limitCredit) || 0;
  if (mode === 'none') return { enforced: false, mode, limitCredit: limit, reason: 'mode=none (metering only)' };
  if (limit <= 0) return { enforced: false, mode, limitCredit: limit, reason: 'limitCredit is 0' };
  return { enforced: true, mode, limitCredit: limit, reason: null };
}

export function createUsageLedger({ file, pricingFor = () => ({}), now = () => new Date() }) {
  function read() {
    if (!existsSync(file)) {
      return { version: LEDGER_VERSION, totals: emptyBucket(), byModel: {}, byDay: {} };
    }
    try {
      const parsed = JSON.parse(readFileSync(file, 'utf8'));
      return {
        version: LEDGER_VERSION,
        totals: { ...emptyBucket(), ...(parsed.totals ?? {}) },
        byModel: parsed.byModel ?? {},
        byDay: parsed.byDay ?? {},
      };
    } catch {
      // A torn ledger must not take the service down: start a fresh one.
      return { version: LEDGER_VERSION, totals: emptyBucket(), byModel: {}, byDay: {} };
    }
  }

  function write(ledger) {
    mkdirSync(dirname(file), { recursive: true });
    writeFileSync(file, `${JSON.stringify(ledger, null, 2)}\n`, 'utf8');
  }

  return {
    file,

    record(entry) {
      const ledger = read();
      const model = String(entry?.model ?? 'unknown');
      const day = now().toISOString().slice(0, 10);
      const credit = computeCredit(entry, pricingFor(model));
      const normalized = {
        in: entry?.in ?? 0,
        out: entry?.out ?? 0,
        cacheHit: entry?.cacheHit ?? 0,
        cacheMiss: entry?.cacheMiss ?? 0,
        credit,
      };

      add(ledger.totals, normalized);
      ledger.byModel[model] = add(ledger.byModel[model] ?? emptyBucket(), normalized);
      ledger.byDay[day] = add(ledger.byDay[day] ?? emptyBucket(), normalized);
      write(ledger);
      return { ...normalized, model, day };
    },

    read,

    summary() {
      const ledger = read();
      return {
        version: ledger.version,
        file: null,
        totals: ledger.totals,
        byModel: ledger.byModel,
        byDay: ledger.byDay,
      };
    },

    /** Remaining credit for the configured quota, or null when metering is off. */
    remaining(config) {
      const quota = quotaEnforcement(config);
      if (!quota.enforced) return null;
      return Math.max(0, quota.limitCredit - read().totals.credit);
    },
  };
}
