// Knowledge asset roots: the framework only manages paths and file-level retrieval.
// Content is owned by editors; this module never writes, never indexes into a database,
// and never returns an absolute path to the model.
import { existsSync, readFileSync, readdirSync, realpathSync, statSync } from 'node:fs';
import { extname, isAbsolute, join, relative, resolve, sep } from 'node:path';
import { isBannedKnowledgeRoot } from './config.mjs';
import { ROOT } from './contract.mjs';

const DEFAULT_EXTENSIONS = ['.md', '.txt', '.json'];
const MAX_FILES_PER_ROOT = 20000;
const MAX_TOTAL_BYTES = 200 * 1024 * 1024;
const LIST_LIMIT = 200;
const SEARCH_TOP = 3;
const SNIPPET_CHARS = 240;
const LIST_CACHE_MS = 60000;

const isHidden = (name) => name.startsWith('.') || name === 'node_modules';

function extensionsFromInclude(include) {
  if (!Array.isArray(include) || include.length === 0) return new Set(DEFAULT_EXTENSIONS);
  const set = new Set();
  for (const pattern of include) {
    const ext = extname(String(pattern).replace(/[*?[\]{}]/g, ''));
    if (ext) set.add(ext.toLowerCase());
  }
  return set.size ? set : new Set(DEFAULT_EXTENSIONS);
}

function toPosix(path) {
  return path.split(sep).join('/');
}

/** Decode UTF-8 strictly; null when the file is not valid UTF-8. */
function decodeStrict(buffer) {
  try {
    return new TextDecoder('utf-8', { fatal: true }).decode(buffer);
  } catch {
    return null;
  }
}

function looksBinary(buffer) {
  const head = buffer.subarray(0, Math.min(buffer.length, 8192));
  return head.includes(0);
}

/** Line number (1-based) and snippet around the first term occurrence. */
function snippetFor(text, terms) {
  const lines = text.split('\n');
  let index = 0;
  for (let i = 0; i < lines.length; i += 1) {
    const lower = lines[i].toLowerCase();
    if (terms.some((term) => lower.includes(term))) {
      index = i;
      break;
    }
  }
  const start = Math.max(0, index - 1);
  const window = lines.slice(start, Math.min(lines.length, index + 3));
  const snippet = window.join('\n').slice(0, SNIPPET_CHARS);
  return { line: index + 1, snippet };
}

export class KnowledgeError extends Error {
  constructor(code, message) {
    super(message);
    this.name = 'KnowledgeError';
    this.code = code;
  }
}

/**
 * @param {object} options
 * @param {object} options.config loaded config
 * @param {string} [options.baseDir] directory of config.json (relative roots resolve here first)
 * @param {string} [options.repoRoot] fallback base for relative roots (default: repo root)
 */
export function createKnowledge({ config, baseDir, repoRoot = ROOT }) {
  const limits = config.knowledge ?? {};
  const maxSnippetBytes = limits.maxSnippetBytes ?? 6144;
  const maxReadBytes = limits.maxReadBytes ?? 8192;

  const roots = (limits.roots ?? []).map((entry) => {
    const raw = String(entry.path ?? '').trim();
    const candidates = isAbsolute(raw) ? [raw] : [join(baseDir ?? repoRoot, raw), join(repoRoot, raw)];
    const existing = candidates.find((candidate) => existsSync(candidate));
    const declared = candidates[0] ?? raw;
    const banned = bannedSegments(declared);
    return {
      id: entry.id ?? 'main',
      declared,
      path: existing ? realpathSync(existing) : null,
      missing: !existing,
      banned,
      include: new Set(extensionsFromInclude(entry.include)),
      maxFileBytes: Number(entry.maxFileBytes) > 0 ? Number(entry.maxFileBytes) : 2 * 1024 * 1024,
      files: null,
      scannedAt: 0,
    };
  });

  /** Single rule source (`config.mjs`): any banned segment in the path rejects the root. */
  function bannedSegments(path) {
    return isBannedKnowledgeRoot(path) ? [String(path)] : [];
  }

  function usableRoots() {
    return roots.filter((root) => !root.missing && !root.banned.length);
  }

  function rootById(id) {
    if (id === undefined || id === null || id === '') {
      const first = usableRoots()[0];
      if (!first) throw new KnowledgeError('assistant.kb_miss', 'no usable knowledge root is configured');
      return first;
    }
    const found = roots.find((root) => root.id === id);
    if (!found) throw new KnowledgeError('assistant.kb_miss', 'unknown knowledge root id');
    if (found.missing) throw new KnowledgeError('assistant.kb_miss', 'knowledge root is missing on disk');
    if (found.banned.length) throw new KnowledgeError('assistant.kb_denied', 'knowledge root points at a banned directory');
    return found;
  }

  /** Cached file inventory (60s) with size/count caps. */
  function inventory(root) {
    if (root.files && Date.now() - root.scannedAt < LIST_CACHE_MS) return root.files;
    const files = [];
    let totalBytes = 0;

    const walk = (dir) => {
      if (files.length >= MAX_FILES_PER_ROOT || totalBytes > MAX_TOTAL_BYTES) return;
      for (const name of readdirSync(dir)) {
        if (isHidden(name)) continue;
        const abs = join(dir, name);
        let info;
        try {
          info = statSync(abs);
        } catch {
          continue;
        }
        if (info.isDirectory()) {
          // Never follow a link that escapes the root, not even for listing.
          let real = null;
          try {
            real = realpathSync(abs);
          } catch {
            continue;
          }
          if (real !== root.path && !real.startsWith(root.path + sep)) continue;
          walk(abs);
          continue;
        }
        if (!info.isFile()) continue;
        if (!root.include.has(extname(name).toLowerCase())) continue;
        if (info.size > root.maxFileBytes) continue;
        files.push({ path: toPosix(relative(root.path, abs)), bytes: info.size, mtimeMs: info.mtimeMs });
        totalBytes += info.size;
      }
    };

    walk(root.path);
    root.files = { entries: files, truncated: files.length >= MAX_FILES_PER_ROOT || totalBytes > MAX_TOTAL_BYTES };
    root.scannedAt = Date.now();
    return root.files;
  }

  /** Resolve a relative path inside the root; every escape becomes kb_denied. */
  function safePath(root, relativePath) {
    if (typeof relativePath !== 'string' || !relativePath.trim()) {
      throw new KnowledgeError('assistant.kb_denied', 'path is required');
    }
    if (isAbsolute(relativePath) || relativePath.includes('\0')) {
      throw new KnowledgeError('assistant.kb_denied', 'absolute paths are not allowed');
    }
    const target = resolve(root.path, relativePath);
    if (target !== root.path && !target.startsWith(root.path + sep)) {
      throw new KnowledgeError('assistant.kb_denied', 'path is outside the asset root');
    }
    if (!existsSync(target)) throw new KnowledgeError('assistant.kb_miss', 'file not found in the asset root');
    const real = realpathSync(target);
    if (real !== root.path && !real.startsWith(root.path + sep)) {
      throw new KnowledgeError('assistant.kb_denied', 'path escapes the asset root through a link');
    }
    if (!statSync(real).isFile()) throw new KnowledgeError('assistant.kb_denied', 'not a file');
    if (!root.include.has(extname(real).toLowerCase())) {
      throw new KnowledgeError('assistant.kb_denied', 'file extension is outside the asset include list');
    }
    return real;
  }

  return {
    roots: () => roots.map((root) => ({
      id: root.id,
      fileCount: root.missing || root.banned.length ? 0 : inventory(root).entries.length,
      missing: root.missing,
      banned: root.banned.length > 0,
    })),

    list({ root: rootId, prefix } = {}) {
      const root = rootById(rootId);
      const { entries, truncated } = inventory(root);
      const filter = typeof prefix === 'string' && prefix ? toPosix(prefix) : '';
      const matching = filter ? entries.filter((entry) => entry.path.startsWith(filter)) : entries;
      return {
        root: root.id,
        entries: matching.slice(0, LIST_LIMIT),
        truncated: truncated || matching.length > LIST_LIMIT,
      };
    },

    search({ query, root: rootId } = {}) {
      const terms = String(query ?? '').toLowerCase().split(/\s+/).filter(Boolean);
      if (!terms.length) throw new KnowledgeError('assistant.kb_denied', 'query is required');
      const root = rootById(rootId);
      const { entries } = inventory(root);
      const hits = [];
      let budget = maxSnippetBytes;

      for (const entry of entries) {
        if (budget <= 0) break;
        const nameHit = terms.some((term) => entry.path.toLowerCase().includes(term));
        let text = null;
        try {
          const buffer = readFileSync(join(root.path, entry.path));
          if (looksBinary(buffer)) continue;
          text = decodeStrict(buffer);
        } catch {
          continue;
        }
        if (text === null) continue;

        const lower = text.toLowerCase();
        if (!terms.every((term) => lower.includes(term))) {
          if (!nameHit) continue;
        }
        const { line, snippet } = snippetFor(text, terms);
        const score = (nameHit ? 5 : 0) + terms.reduce((sum, term) => sum + (lower.split(term).length - 1), 0);
        const clipped = snippet.slice(0, Math.max(0, Math.min(SNIPPET_CHARS, budget)));
        hits.push({ root: root.id, path: entry.path, line, snippet: clipped, score });
        budget -= Buffer.byteLength(clipped);
      }

      hits.sort((a, b) => b.score - a.score || a.path.localeCompare(b.path));
      return {
        hits: hits.slice(0, SEARCH_TOP).map(({ score, ...rest }) => rest),
        truncated: hits.length > SEARCH_TOP,
      };
    },

    read({ path: relativePath, offset = 0, limit } = {}) {
      // No root hint in the contract for kb.read: probe usable roots in order.
      let root = null;
      let real = null;
      let lastError = null;
      for (const candidate of usableRoots()) {
        try {
          real = safePath(candidate, relativePath);
          root = candidate;
          break;
        } catch (error) {
          lastError = error;
          if (error.code === 'assistant.kb_miss') continue;
          throw error;
        }
      }
      if (!root || !real) {
        throw lastError ?? new KnowledgeError('assistant.kb_miss', 'file not found in any asset root');
      }
      const info = statSync(real);
      if (info.size > root.maxFileBytes) {
        throw new KnowledgeError('assistant.kb_denied', 'file exceeds the per-root size limit');
      }
      const buffer = readFileSync(real);
      if (looksBinary(buffer)) throw new KnowledgeError('assistant.kb_denied', 'binary files are not readable');
      const text = decodeStrict(buffer);
      if (text === null) throw new KnowledgeError('assistant.kb_denied', 'file is not valid UTF-8');

      const start = Number.isInteger(offset) && offset > 0 ? Math.min(offset, buffer.length) : 0;
      const maxBytes = Math.min(Number.isInteger(limit) && limit > 0 ? limit : maxReadBytes, maxReadBytes);
      const slice = buffer.subarray(start, start + maxBytes);
      const decoded = decodeStrict(slice) ?? new TextDecoder('utf-8').decode(slice);
      return {
        root: root.id,
        path: toPosix(relativePath),
        offset: start,
        text: decoded,
        truncated: start + maxBytes < buffer.length,
      };
    },

    /** Last successful directory scan (ISO), or null before the first scan. */
    builtAt() {
      const stamps = roots.map((root) => root.scannedAt).filter((value) => value > 0);
      return stamps.length ? new Date(Math.max(...stamps)).toISOString() : null;
    },
  };
}
