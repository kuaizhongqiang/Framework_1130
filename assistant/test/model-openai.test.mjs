import assert from 'node:assert/strict';
import test from 'node:test';
import { loadConfig } from '../src/config.mjs';
import { createOpenAiCompatibleModel, ModelError } from '../src/model/openai.mjs';
import { resolveModel } from '../src/model/resolve.mjs';
import { done, send, sseHead, startGateway } from '../test-support/mock-gateway.mjs';

async function collect(iterable) {
  const chunks = [];
  for await (const chunk of iterable) chunks.push(chunk);
  return chunks;
}

test('text stream yields deltas then finish with provider usage and cache counters', async () => {
  const gateway = await startGateway((request, response) => {
    sseHead(response);
    send(response, { choices: [{ delta: { content: 'Hel' } }] });
    send(response, { choices: [{ delta: { content: 'lo' } }] });
    send(response, {
      choices: [{ delta: {}, finish_reason: 'stop' }],
      usage: { prompt_tokens: 7, completion_tokens: 2, prompt_cache_hit_tokens: 5, prompt_cache_miss_tokens: 2 },
    });
    done(response);
  });
  try {
    const model = createOpenAiCompatibleModel({ id: 'm1', baseURL: gateway.url, apiKey: 'k' });
    const chunks = await collect(model.stream({ messages: [{ role: 'user', content: 'hi' }] }));

    assert.deepEqual(
      chunks.filter((chunk) => chunk.type === 'delta').map((chunk) => chunk.text),
      ['Hel', 'lo'],
    );
    const finish = chunks.at(-1);
    assert.equal(finish.type, 'finish');
    assert.equal(finish.reason, 'stop');
    assert.deepEqual(finish.usage, { in: 7, out: 2, cacheHit: 5, cacheMiss: 2, estimated: false });

    const sent = gateway.requests[0];
    assert.equal(sent.url, '/v1/chat/completions');
    assert.equal(sent.headers.authorization, 'Bearer k');
    assert.equal(sent.body.model, 'm1');
    assert.equal(sent.body.stream, true);
    assert.equal(sent.body.tools, undefined, 'no tools must be sent when the tool list is empty');
  } finally {
    await gateway.close();
  }
});

test('fragmented tool_calls deltas merge into one parsed call', async () => {
  const gateway = await startGateway((_request, response) => {
    sseHead(response);
    send(response, {
      choices: [{ delta: { tool_calls: [{ index: 0, id: 'call_1', type: 'function', function: { name: 'step.jump', arguments: '' } }] } }],
    });
    send(response, { choices: [{ delta: { tool_calls: [{ index: 0, function: { arguments: '{"process":' } }] } }] });
    send(response, { choices: [{ delta: { tool_calls: [{ index: 0, function: { arguments: '2,"step":3}' } }] } }] });
    send(response, { choices: [{ delta: {}, finish_reason: 'tool_calls' }] });
    done(response);
  });
  try {
    const model = createOpenAiCompatibleModel({ id: 'm1', baseURL: gateway.url, apiKey: 'k' });
    const chunks = await collect(model.stream({ messages: [{ role: 'user', content: 'jump' }] }));
    const call = chunks.find((chunk) => chunk.type === 'tool_call');
    assert.ok(call);
    assert.equal(call.callId, 'call_1');
    assert.equal(call.name, 'step.jump');
    assert.deepEqual(call.args, { process: 2, step: 3 });
  } finally {
    await gateway.close();
  }
});

test('thinking-mode reasoning is collected and surfaced before the tool call', async () => {
  const gateway = await startGateway((_request, response) => {
    sseHead(response);
    send(response, { choices: [{ delta: { reasoning_content: '先看看' } }] });
    send(response, { choices: [{ delta: { reasoning_content: '状态。' } }] });
    send(response, { choices: [{ delta: { content: '好' } }] });
    send(response, {
      choices: [
        {
          delta: {
            tool_calls: [{ index: 0, id: 'call_r1', type: 'function', function: { name: 'state_read', arguments: '{}' } }],
          },
        },
      ],
    });
    send(response, { choices: [{ delta: {}, finish_reason: 'tool_calls' }] });
    done(response);
  });
  try {
    const model = createOpenAiCompatibleModel({ id: 'm1', baseURL: gateway.url, apiKey: 'k' });
    const chunks = await collect(model.stream({ messages: [{ role: 'user', content: 'hi' }] }));
    const reasoning = chunks.find((chunk) => chunk.type === 'reasoning');
    assert.equal(reasoning.text, '先看看状态。');
    assert.deepEqual(
      chunks.filter((chunk) => chunk.type === 'delta').map((chunk) => chunk.text),
      ['好'],
      'reasoning must not leak into the visible answer',
    );
    const call = chunks.find((chunk) => chunk.type === 'tool_call');
    assert.equal(call.name, 'state.read');
  } finally {
    await gateway.close();
  }
});

test('tool names are sanitized on the wire and mapped back to canonical dotted names', async () => {
  const gateway = await startGateway((_request, response) => {
    sseHead(response);
    send(response, {
      choices: [
        {
          delta: {
            tool_calls: [
              { index: 0, id: 'call_9', type: 'function', function: { name: 'ui_navigate', arguments: '{"view":"knowledge"}' } },
            ],
          },
        },
      ],
    });
    send(response, { choices: [{ delta: {}, finish_reason: 'tool_calls' }] });
    done(response);
  });
  try {
    const model = createOpenAiCompatibleModel({ id: 'm1', baseURL: gateway.url, apiKey: 'k' });
    const tools = [
      { type: 'function', function: { name: 'ui.navigate', description: 'go', parameters: { type: 'object', properties: {} } } },
    ];
    const chunks = await collect(model.stream({ messages: [{ role: 'user', content: 'go' }], tools }));

    const call = chunks.find((chunk) => chunk.type === 'tool_call');
    assert.equal(call.name, 'ui.navigate', 'incoming wire name maps back to the canonical dotted name');
    assert.deepEqual(call.args, { view: 'knowledge' });

    const sent = gateway.requests[0].body.tools;
    assert.equal(sent[0].function.name, 'ui_navigate', 'providers reject dots in function names');
    assert.match(sent[0].function.name, /^[A-Za-z0-9_-]+$/);
  } finally {
    await gateway.close();
  }
});

test('unparsable tool arguments surface as upstream_error, not a silent empty call', async () => {
  const gateway = await startGateway((_request, response) => {
    sseHead(response);
    send(response, {
      choices: [{ delta: { tool_calls: [{ index: 0, id: 'c1', function: { name: 'step.jump', arguments: '{oops' } }] } }],
    });
    send(response, { choices: [{ delta: {}, finish_reason: 'tool_calls' }] });
    done(response);
  });
  try {
    const model = createOpenAiCompatibleModel({ id: 'm1', baseURL: gateway.url, apiKey: 'k' });
    await assert.rejects(
      () => collect(model.stream({ messages: [{ role: 'user', content: 'x' }] })),
      (error) => error instanceof ModelError && error.code === 'assistant.upstream_error',
    );
  } finally {
    await gateway.close();
  }
});

test('image blocks are forwarded as OpenAI content parts', async () => {
  const gateway = await startGateway((_request, response) => {
    sseHead(response);
    send(response, { choices: [{ delta: { content: 'seen' }, finish_reason: 'stop' }] });
    done(response);
  });
  try {
    const model = createOpenAiCompatibleModel({ id: 'm1', baseURL: gateway.url, apiKey: 'k' });
    const messages = [
      {
        role: 'user',
        content: [
          { type: 'text', text: 'what is on screen?' },
          { type: 'image_url', image_url: { url: 'data:image/jpeg;base64,AAAA' } },
        ],
      },
    ];
    const chunks = await collect(model.stream({ messages }));
    assert.equal(chunks.find((chunk) => chunk.type === 'delta').text, 'seen');

    const sentMessages = gateway.requests[0].body.messages;
    assert.equal(sentMessages[0].content[1].image_url.url, 'data:image/jpeg;base64,AAAA');
    assert.equal(gateway.requests[0].body.tools, undefined);
  } finally {
    await gateway.close();
  }
});

test('provider failures map to assistant error codes', async () => {
  const cases = [
    { status: 401, headers: {}, code: 'assistant.auth_failed' },
    { status: 403, headers: {}, code: 'assistant.auth_failed' },
    { status: 429, headers: { 'retry-after': '3' }, code: 'assistant.rate_limited', retryAfterMs: 3000 },
    { status: 500, headers: {}, code: 'assistant.upstream_error' },
  ];

  for (const entry of cases) {
    const gateway = await startGateway((_request, response) => {
      response.writeHead(entry.status, { 'content-type': 'application/json', ...entry.headers });
      response.end(JSON.stringify({ error: { message: 'nope' } }));
    });
    try {
      const model = createOpenAiCompatibleModel({ id: 'm1', baseURL: gateway.url, apiKey: 'k' });
      await assert.rejects(
        () => collect(model.stream({ messages: [{ role: 'user', content: 'x' }] })),
        (error) => {
          assert.equal(error.code, entry.code);
          if (entry.retryAfterMs) assert.equal(error.retryAfterMs, entry.retryAfterMs);
          return true;
        },
      );
    } finally {
      await gateway.close();
    }
  }
});

test('unsupported protocol is rejected at construction time', () => {
  assert.throws(
    () => createOpenAiCompatibleModel({ id: 'm', baseURL: 'http://127.0.0.1:1/v1', apiKey: 'k', protocol: 'anthropic-messages' }),
    (error) => error instanceof ModelError && error.code === 'assistant.protocol_unsupported',
  );
});

test('resolveModel explains why no adapter exists instead of silently falling back', () => {
  const base = loadConfig({ LOCALAPPDATA: 'C:/tmp/assistant-test' });

  assert.equal(resolveModel({ ...base, activeProvider: null }).code, 'assistant.no_provider');

  const anthropic = {
    ...base,
    activeProvider: 'p',
    defaultModel: 'm',
    providers: { p: { protocol: 'anthropic-messages', baseURL: 'http://127.0.0.1:1/v1', models: [{ id: 'm' }] } },
  };
  assert.equal(resolveModel(anthropic).code, 'assistant.protocol_unsupported');

  const noKey = {
    ...base,
    activeProvider: 'p',
    defaultModel: 'm',
    providers: { p: { protocol: 'openai-completions', baseURL: 'http://127.0.0.1:1/v1', apiKeyEnv: 'NOPE_MISSING_KEY', models: [{ id: 'm' }] } },
  };
  assert.equal(resolveModel(noKey, { env: {} }).code, 'assistant.no_provider');

  const ok = {
    ...base,
    activeProvider: 'p',
    defaultModel: 'm',
    providers: { p: { protocol: 'openai-completions', baseURL: 'http://127.0.0.1:1/v1', models: [{ id: 'm' }] } },
  };
  const env = { ASSISTANT_API_KEY: 'k' };
  assert.equal(resolveModel(ok, { env }).model.id, 'm');
  assert.equal(resolveModel(ok, { env }).model.endpoint, 'http://127.0.0.1:1/v1/chat/completions');
});
