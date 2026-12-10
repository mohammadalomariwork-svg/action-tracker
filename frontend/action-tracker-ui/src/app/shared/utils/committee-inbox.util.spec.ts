import { ActionPriority } from '../../core/models/action-item.model';
import { cm2 } from '../testing/cm2-fixtures';
import {
  CommitteeConvertForm, DISMISS_REASON_MAX, actionLabel, committeeConvertBody, committeeSourceDate, meetingLabel,
} from './committee-inbox.util';

describe('committee-inbox.util (WO-2026-15 CM-2)', () => {
  describe('committeeSourceDate — client copy of CommitteeInboxRules.SourceDate', () => {
    it('is the meeting day when it is today or earlier', () => {
      expect(committeeSourceDate('2026-12-08T00:00:00.000Z', '2026-12-10')).toBe('2026-12-08');
      expect(committeeSourceDate('2026-12-10T00:00:00.000Z', '2026-12-10')).toBe('2026-12-10');
    });

    it('is none when the meeting is after today (the source rule refuses a future date)', () => {
      expect(committeeSourceDate('2026-12-11T00:00:00.000Z', '2026-12-10')).toBe('');
      expect(committeeSourceDate(cm2().pageThree.data.items[1].meetingDate, '2026-12-10')).toBe('');
    });

    it('is none without a meeting date', () => {
      expect(committeeSourceDate(null, '2026-12-10')).toBe('');
      expect(committeeSourceDate(undefined, '2026-12-10')).toBe('');
    });
  });

  it('the dismiss reason limit is the server\'s', () => {
    expect(DISMISS_REASON_MAX).toBe(cm2().limits.reasonMax);
  });

  it('names the meeting and the action only when the committees system sent a number', () => {
    const [english, , long] = cm2().pageThree.data.items;
    expect(meetingLabel(english)).toBe('Meeting 12');
    expect(actionLabel(english)).toBe('Action 3');
    expect(meetingLabel(long)).toBeNull();
    expect(actionLabel(long)).toBeNull();
    expect(meetingLabel({ meetingNumber: '  ' })).toBeNull();
  });

  describe('committeeConvertBody — what Create action sends', () => {
    const base: CommitteeConvertForm = {
      kind: 'workspace', workspaceId: 'ws-1', projectId: 'p-1', milestoneId: 'm-1',
      title: '  Review the plan  ', description: 'Text', startDate: '', dueDate: '2026-12-17',
      priority: ActionPriority.High, otherAssigneeIds: [], tags: [],
    };

    it('a workspace: the workspace only — never a project or a milestone', () => {
      const body = committeeConvertBody(base, 'u-me');
      expect(body).toEqual({
        workspaceId: 'ws-1', title: 'Review the plan', description: 'Text', startDate: null, dueDate: '2026-12-17',
        priority: ActionPriority.High, assigneeIds: [],
      });
      expect('projectId' in body).toBeFalse();
      expect('milestoneId' in body).toBeFalse();
      expect('tags' in body).toBeFalse();
    });

    it('a project: the project and its named milestone — never the workspace', () => {
      const body = committeeConvertBody({ ...base, kind: 'project' }, 'u-me');
      expect(body.projectId).toBe('p-1');
      expect(body.milestoneId).toBe('m-1');
      expect('workspaceId' in body).toBeFalse();
    });

    it('a project with the General milestone sends no milestone (the server places it)', () => {
      const body = committeeConvertBody({ ...base, kind: 'project', milestoneId: '' }, 'u-me');
      expect(body.projectId).toBe('p-1');
      expect('milestoneId' in body).toBeFalse();
    });

    it('leaves the caller out of the other assignees (the server adds them first) and sends each person once', () => {
      const body = committeeConvertBody({ ...base, otherAssigneeIds: ['u-sara', 'U-ME', 'u-sara', '', 'u-khalid'] }, 'u-me');
      expect(body.assigneeIds).toEqual(['u-sara', 'u-khalid']);
    });

    it('sends the planned start when there is one, the priority as its number, and cleaned tags when there are any', () => {
      const body = committeeConvertBody(
        { ...base, startDate: '2026-12-14', priority: '3' as unknown as ActionPriority, tags: [' budget ', 'Budget', 'IT'] }, 'u-me');
      expect(body.startDate).toBe('2026-12-14');
      expect(body.priority).toBe(ActionPriority.High);
      expect(body.tags).toEqual(['budget', 'IT']);
    });
  });
});
