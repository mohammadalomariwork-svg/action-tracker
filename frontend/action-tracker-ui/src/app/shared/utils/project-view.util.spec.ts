import {
  DEFAULT_PROJECT_VIEW, PROJECT_VIEWS, PROJECT_VIEW_STORAGE_KEY, parseProjectView, readStoredProjectView,
  resolveProjectView, storeProjectView,
} from './project-view.util';

describe('project-view.util (WO-2026-11 P-3)', () => {
  it('opens on the Gantt by default', () => {
    expect(DEFAULT_PROJECT_VIEW).toBe('gantt');
    expect(resolveProjectView(null, null)).toBe('gantt');
    expect(resolveProjectView(undefined, undefined)).toBe('gantt');
  });

  it('takes ?view= first (deep link), then the stored choice', () => {
    expect(resolveProjectView('list', 'gantt')).toBe('list');
    expect(resolveProjectView('gantt', 'list')).toBe('gantt');
    expect(resolveProjectView(null, 'list')).toBe('list');
  });

  it('ignores unknown values, case and spaces', () => {
    expect(parseProjectView(' List ')).toBe('list');
    expect(parseProjectView('GANTT')).toBe('gantt');
    expect(parseProjectView('kanban')).toBeNull();
    expect(parseProjectView(1)).toBeNull();
    expect(resolveProjectView('kanban', 'list')).toBe('list');
    expect(resolveProjectView('kanban', 'board')).toBe('gantt');
  });

  it('remembers a choice under its own key and reads it back', () => {
    const store = new Map<string, string>();
    const storage = { getItem: (k: string) => store.get(k) ?? null, setItem: (k: string, v: string) => { store.set(k, v); } };
    storeProjectView('list', storage);
    expect(store.get(PROJECT_VIEW_STORAGE_KEY)).toBe('list');
    expect(readStoredProjectView(storage)).toBe('list');
  });

  it('knows the Risks view (WO-2026-11 P-5): deep link, stored choice, any case', () => {
    expect(parseProjectView('risks')).toBe('risks');
    expect(parseProjectView(' RISKS ')).toBe('risks');
    expect(resolveProjectView('risks', 'gantt')).toBe('risks');
    expect(resolveProjectView(null, 'risks')).toBe('risks');
    expect(resolveProjectView('list', 'risks')).toBe('list');
    expect(resolveProjectView('risk', null)).toBe('gantt');
    const store = new Map<string, string>();
    storeProjectView('risks', { setItem: (k: string, v: string) => { store.set(k, v); } });
    expect(store.get(PROJECT_VIEW_STORAGE_KEY)).toBe('risks');
  });

  it('knows the Status updates view (WO-2026-12 F-2): deep link from the notifications, stored choice', () => {
    expect(parseProjectView('updates')).toBe('updates');
    expect(parseProjectView(' Updates ')).toBe('updates');
    expect(resolveProjectView('updates', 'gantt')).toBe('updates');
    expect(resolveProjectView(null, 'updates')).toBe('updates');
    expect(resolveProjectView('status-updates', null)).toBe('gantt');
    const store = new Map<string, string>();
    storeProjectView('updates', { setItem: (k: string, v: string) => { store.set(k, v); } });
    expect(store.get(PROJECT_VIEW_STORAGE_KEY)).toBe('updates');
  });

  it('knows the Decisions view (WO-2026-12 F-3): deep link from the notifications, stored choice', () => {
    expect(PROJECT_VIEWS.slice(0, 7)).toEqual(['gantt', 'list', 'details', 'people', 'risks', 'updates', 'decisions']);
    expect(parseProjectView('decisions')).toBe('decisions');
    expect(parseProjectView(' Decisions ')).toBe('decisions');
    expect(resolveProjectView('decisions', 'gantt')).toBe('decisions');
    expect(resolveProjectView(null, 'decisions')).toBe('decisions');
    expect(resolveProjectView('decision', null)).toBe('gantt');
    const store = new Map<string, string>();
    storeProjectView('decisions', { setItem: (k: string, v: string) => { store.set(k, v); } });
    expect(store.get(PROJECT_VIEW_STORAGE_KEY)).toBe('decisions');
  });

  it('knows the Meetings view (WO-2026-14 MM-4), last: deep link from the import notification, stored choice', () => {
    expect(PROJECT_VIEWS).toEqual(['gantt', 'list', 'details', 'people', 'risks', 'updates', 'decisions', 'meetings']);
    expect(parseProjectView(' Meetings ')).toBe('meetings');
    expect(resolveProjectView('meetings', 'gantt')).toBe('meetings');
    expect(resolveProjectView(null, 'meetings')).toBe('meetings');
    expect(resolveProjectView('meeting', null)).toBe('gantt');
    const store = new Map<string, string>();
    storeProjectView('meetings', { setItem: (k: string, v: string) => { store.set(k, v); } });
    expect(store.get(PROJECT_VIEW_STORAGE_KEY)).toBe('meetings');
  });

  it('knows the Details and People views (2026-12-08), right after List', () => {
    expect(PROJECT_VIEWS.slice(0, 4)).toEqual(['gantt', 'list', 'details', 'people']);
    expect(parseProjectView(' Details ')).toBe('details');
    expect(parseProjectView('PEOPLE')).toBe('people');
    expect(resolveProjectView('details', 'gantt')).toBe('details');
    expect(resolveProjectView(null, 'people')).toBe('people');
    expect(resolveProjectView('detail', null)).toBe('gantt');
    expect(resolveProjectView('team', 'details')).toBe('details');
    const store = new Map<string, string>();
    storeProjectView('people', { setItem: (k: string, v: string) => { store.set(k, v); } });
    expect(store.get(PROJECT_VIEW_STORAGE_KEY)).toBe('people');
  });

  it('works without storage or when storage throws', () => {
    const throwing = { getItem: () => { throw new Error('blocked'); }, setItem: () => { throw new Error('blocked'); } };
    expect(readStoredProjectView(null)).toBeNull();
    expect(readStoredProjectView(throwing)).toBeNull();
    expect(() => storeProjectView('list', throwing)).not.toThrow();
    expect(() => storeProjectView('list', null)).not.toThrow();
  });
});
