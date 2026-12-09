import { TestBed } from '@angular/core/testing';

import { DASHBOARD_WORKSPACE_MEMORY_KEY, DashboardWorkspaceMemory } from './dashboard-workspace-memory';

const D1 = 'db100000-0000-4000-8000-0000000000d1';
const D2 = 'db100000-0000-4000-8000-0000000000d2';
const W1 = 'db100000-0000-4000-8000-000000000001';
const W2 = 'db100000-0000-4000-8000-000000000002';

// WO-2026-15 DB-1: the workspace chosen on each dashboard, for the session and one user.
describe('DashboardWorkspaceMemory', () => {
  let memory: DashboardWorkspaceMemory;
  beforeEach(() => {
    sessionStorage.removeItem(DASHBOARD_WORKSPACE_MEMORY_KEY);
    memory = TestBed.inject(DashboardWorkspaceMemory);
  });
  afterEach(() => sessionStorage.removeItem(DASHBOARD_WORKSPACE_MEMORY_KEY));

  it('per dashboard: a workspace, "all" as \'\', nothing when none was chosen', () => {
    memory.set('u1', D1, W1.toUpperCase());
    memory.set('u1', D2, '');
    expect(memory.get('u1', D1)).withContext('read as the address reads an id').toBe(W1);
    expect(memory.get('u1', D2)).toBe('');
    expect(memory.get('u1', 'db100000-0000-4000-8000-0000000000d3')).toBeUndefined();
    memory.set('u1', D1, W2);
    expect(memory.get('u1', D1)).toBe(W2);
  });

  it('forget drops one dashboard\'s choice only', () => {
    memory.set('u1', D1, W1);
    memory.set('u1', D2, W2);
    memory.forget('u1', D1);
    expect(memory.get('u1', D1)).toBeUndefined();
    expect(memory.get('u1', D2)).toBe(W2);
  });

  it('kept in sessionStorage, for the session only — not localStorage', () => {
    const before = localStorage.length;
    memory.set('u1', D1, W1);
    expect(JSON.parse(sessionStorage.getItem(DASHBOARD_WORKSPACE_MEMORY_KEY)!)).toEqual({ user: 'u1', choices: { [D1]: W1 } });
    expect(localStorage.length).toBe(before);
  });

  it('another user\'s choices read as nothing, and are replaced by theirs', () => {
    memory.set('u1', D1, W1);
    expect(memory.get('u2', D1)).toBeUndefined();
    memory.set('u2', D2, W2);
    expect(memory.get('u1', D1)).toBeUndefined();
    expect(memory.get('u2', D2)).toBe(W2);
  });

  it('without a user nothing is kept or read', () => {
    memory.set(null, D1, W1);
    expect(sessionStorage.getItem(DASHBOARD_WORKSPACE_MEMORY_KEY)).toBeNull();
    memory.set('u1', D1, W1);
    expect(memory.get(undefined, D1)).toBeUndefined();
  });

  it('what is not a choice reads as nothing: garbage, a value that is not an id', () => {
    sessionStorage.setItem(DASHBOARD_WORKSPACE_MEMORY_KEY, '{not json');
    expect(memory.get('u1', D1)).toBeUndefined();
    sessionStorage.setItem(DASHBOARD_WORKSPACE_MEMORY_KEY, JSON.stringify({ user: 'u1', choices: { [D1]: '<script>' } }));
    expect(memory.get('u1', D1)).toBeUndefined();
    sessionStorage.setItem(DASHBOARD_WORKSPACE_MEMORY_KEY, JSON.stringify({ user: 'u1', choices: null }));
    expect(memory.get('u1', D1)).toBeUndefined();
    memory.set('u1', D1, W1);
    expect(memory.get('u1', D1)).withContext('garbage is replaced').toBe(W1);
  });

  it('a storage that refuses to write is no error', () => {
    spyOn(Storage.prototype, 'setItem').and.throwError('QuotaExceededError');
    expect(() => memory.set('u1', D1, W1)).not.toThrow();
  });
});
