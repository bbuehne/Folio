import { beforeEach, describe, expect, it } from 'vitest';
import { BridgeRequestError } from '../../../src/bridge/client';
import { timeoutOf } from '../../../src/bridge/catalogue';
import { BRIDGE_PROBLEM_ACTION, BRIDGE_PROBLEM_TITLE, bridgeProblemSummary, classifyHandshakeFailure, showBridgeProblem } from '../../../src/host/bridgeProblem';

const mismatch = (details?: Record<string, unknown>): BridgeRequestError =>
  new BridgeRequestError({ code: 'version_mismatch', message: 'Host speaks protocol version 2.', ...(details === undefined ? {} : { details }) });

describe('classifyHandshakeFailure', () => {
  it('reports a version mismatch with the host version from the reply', () => {
    expect(classifyHandshakeFailure(mismatch({ hostProtocolVersion: 2 }), 1)).toEqual({ kind: 'versionMismatch', pageVersion: 1, hostVersion: 2 });
  });

  it('reports a version mismatch even when the reply carries no usable host version', () => {
    expect(classifyHandshakeFailure(mismatch(), 1)).toEqual({ kind: 'versionMismatch', pageVersion: 1, hostVersion: undefined });
    expect(classifyHandshakeFailure(mismatch({ hostProtocolVersion: 'two' }), 1)).toEqual({ kind: 'versionMismatch', pageVersion: 1, hostVersion: undefined });
  });

  it('reports a host that never answers hello (the catalogue timeout)', () => {
    const e = new BridgeRequestError({ code: 'timeout', message: 'no response' });
    expect(classifyHandshakeFailure(e, 1)).toEqual({ kind: 'noAnswer', pageVersion: 1 });
  });

  it('leaves compatible-path and other failures alone', () => {
    expect(classifyHandshakeFailure(new BridgeRequestError({ code: 'bad_request', message: 'x' }), 1)).toBeUndefined();
    expect(classifyHandshakeFailure(new Error('boom'), 1)).toBeUndefined();
    expect(classifyHandshakeFailure(undefined, 1)).toBeUndefined();
  });

  it('bounds the hello wait by the catalogue timeout of 10 s', () => {
    expect(timeoutOf('bridge.hello')).toBe(10000);
  });
});

describe('showBridgeProblem', () => {
  beforeEach(() => {
    document.body.replaceChildren();
  });

  it('builds an alert with a focused heading, the facts and the action, and hides the editor', () => {
    const app = document.createElement('div');
    app.id = 'app';
    document.body.append(app);
    const view = showBridgeProblem(document, app, { kind: 'versionMismatch', pageVersion: 1, hostVersion: 2 });
    expect(view.getAttribute('role')).toBe('alert');
    const heading = view.querySelector('h1');
    expect(heading?.textContent).toBe(BRIDGE_PROBLEM_TITLE);
    expect(heading?.getAttribute('tabindex')).toBe('-1');
    expect(document.activeElement).toBe(heading);
    expect(view.textContent).toContain("Folio's bridge is version 2, but the editor page uses version 1.");
    expect(view.textContent).toContain(BRIDGE_PROBLEM_ACTION);
    expect(app.hidden).toBe(true);
    expect(app.hasAttribute('inert')).toBe(true);
  });

  it('has nothing interactive in it', () => {
    const view = showBridgeProblem(document, null, { kind: 'noAnswer', pageVersion: 1 });
    expect(view.querySelectorAll('button, a, input, select, textarea, [tabindex]:not(h1)')).toHaveLength(0);
    expect(view.dataset['folioBridgeProblem']).toBe('noAnswer');
  });

  it('describes a missing host version and a silent host in plain words', () => {
    expect(bridgeProblemSummary({ kind: 'versionMismatch', pageVersion: 1, hostVersion: undefined })).toContain('a different version');
    expect(bridgeProblemSummary({ kind: 'noAnswer', pageVersion: 1 })).toContain('no answer');
  });
});
