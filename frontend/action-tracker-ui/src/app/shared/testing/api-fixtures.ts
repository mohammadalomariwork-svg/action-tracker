/**
 * Responses as the API serialises them (WO-2026-11, 2026-12-03): generated from the DTOs
 * (`ActionItemResponseDto`, `RecentActivityDto`, `ManagementDashboardDto`) with the API's own
 * JSON options — camelCase enum strings (`status: 'deferred'`, the number in `statusCode`),
 * dates as `yyyy-MM-ddTHH:mm:ss.fffZ`, null properties left out. `/management`'s recent
 * activity and at-risk rows send the PascalCase name (`'InProgress'`).
 *
 * Use these in specs instead of hand-written objects typed with the numeric enums: the
 * `ActionItem` model types `status` / `priority` as numbers, the API does not.
 */

/** One action item per status, To Do … Cancelled (ids 00000001 … 00000007); priorities cycle Low, Medium, High, Critical. */
export const API_ACTION_ITEMS: ReadonlyArray<Record<string, unknown>> = [
  {
    id: '00000001-1111-4222-8333-444444444444',
    actionId: 'ACT-1041',
    title: 'ToDo item',
    description: '',
    workspaceId: 'aaaaaaaa-1111-4222-8333-444444444444',
    workspaceTitle: 'Digital Services',
    projectId: 'bbbbbbbb-1111-4222-8333-444444444444',
    projectName: 'Campus network refresh',
    isStandalone: false,
    priority: 'low',
    status: 'toDo',
    dueDate: '2026-12-10T00:00:00.000Z',
    addedAfterBaseline: false,
    progress: 40,
    isEscalated: false,
    subItemCount: 0,
    subItemDoneCount: 0,
    createdAt: '2026-11-20T06:15:42.123Z',
    updatedAt: '2026-11-23T06:15:42.123Z',
    isDeleted: false,
    tags: [
      {
        id: 'cccccccc-1111-4222-8333-444444444444',
        name: 'audit'
      }
    ],
    canWork: true,
    canDelete: true,
    canEdit: true,
    plannedDatesFrozen: false,
    canRequestDateChange: false,
    viaProjectRole: false,
    assignees: [
      {
        userId: 'u-17',
        fullName: 'Hessa Al Mansoori',
        email: 'hessa@example.org'
      }
    ],
    escalations: [],
    statusCode: 1,
    priorityCode: 1,
    statusLabel: 'To Do',
    priorityLabel: 'Low',
    daysUntilDue: 7,
    isOverdue: false
  },
  {
    id: '00000002-1111-4222-8333-444444444444',
    actionId: 'ACT-1042',
    title: 'InProgress item',
    description: '',
    workspaceId: 'aaaaaaaa-1111-4222-8333-444444444444',
    workspaceTitle: 'Digital Services',
    isStandalone: true,
    priority: 'medium',
    status: 'inProgress',
    dueDate: '2026-12-10T00:00:00.000Z',
    actualStartDate: '2026-11-24T00:00:00.000Z',
    addedAfterBaseline: false,
    progress: 40,
    isEscalated: false,
    subItemCount: 0,
    subItemDoneCount: 0,
    createdAt: '2026-11-20T06:15:42.123Z',
    updatedAt: '2026-11-23T06:15:42.123Z',
    isDeleted: false,
    tags: [
      {
        id: 'cccccccc-1111-4222-8333-444444444444',
        name: 'audit'
      }
    ],
    canWork: true,
    canDelete: true,
    canEdit: true,
    plannedDatesFrozen: false,
    canRequestDateChange: false,
    viaProjectRole: false,
    assignees: [
      {
        userId: 'u-17',
        fullName: 'Hessa Al Mansoori',
        email: 'hessa@example.org'
      }
    ],
    escalations: [],
    statusCode: 2,
    priorityCode: 2,
    statusLabel: 'In Progress',
    priorityLabel: 'Medium',
    daysUntilDue: 7,
    isOverdue: false
  },
  {
    id: '00000003-1111-4222-8333-444444444444',
    actionId: 'ACT-1043',
    title: 'InReview item',
    description: '',
    workspaceId: 'aaaaaaaa-1111-4222-8333-444444444444',
    workspaceTitle: 'Digital Services',
    projectId: 'bbbbbbbb-1111-4222-8333-444444444444',
    projectName: 'Campus network refresh',
    isStandalone: false,
    priority: 'high',
    status: 'inReview',
    dueDate: '2026-12-10T00:00:00.000Z',
    addedAfterBaseline: false,
    progress: 40,
    isEscalated: false,
    subItemCount: 0,
    subItemDoneCount: 0,
    createdAt: '2026-11-20T06:15:42.123Z',
    updatedAt: '2026-11-23T06:15:42.123Z',
    isDeleted: false,
    tags: [
      {
        id: 'cccccccc-1111-4222-8333-444444444444',
        name: 'audit'
      }
    ],
    canWork: true,
    canDelete: true,
    canEdit: true,
    plannedDatesFrozen: false,
    canRequestDateChange: false,
    viaProjectRole: false,
    assignees: [
      {
        userId: 'u-17',
        fullName: 'Hessa Al Mansoori',
        email: 'hessa@example.org'
      }
    ],
    escalations: [],
    statusCode: 3,
    priorityCode: 3,
    statusLabel: 'In Review',
    priorityLabel: 'High',
    daysUntilDue: 7,
    isOverdue: false
  },
  {
    id: '00000004-1111-4222-8333-444444444444',
    actionId: 'ACT-1044',
    title: 'Done item',
    description: '',
    workspaceId: 'aaaaaaaa-1111-4222-8333-444444444444',
    workspaceTitle: 'Digital Services',
    isStandalone: true,
    priority: 'critical',
    status: 'done',
    dueDate: '2026-12-10T00:00:00.000Z',
    actualStartDate: '2026-11-24T00:00:00.000Z',
    actualEndDate: '2026-12-01T00:00:00.000Z',
    actualEndVarianceDays: -9,
    addedAfterBaseline: false,
    progress: 100,
    isEscalated: false,
    subItemCount: 0,
    subItemDoneCount: 0,
    createdAt: '2026-11-20T06:15:42.123Z',
    updatedAt: '2026-11-23T06:15:42.123Z',
    isDeleted: false,
    tags: [
      {
        id: 'cccccccc-1111-4222-8333-444444444444',
        name: 'audit'
      }
    ],
    canWork: true,
    canDelete: true,
    canEdit: true,
    plannedDatesFrozen: false,
    canRequestDateChange: false,
    viaProjectRole: false,
    assignees: [
      {
        userId: 'u-17',
        fullName: 'Hessa Al Mansoori',
        email: 'hessa@example.org'
      }
    ],
    escalations: [],
    statusCode: 4,
    priorityCode: 4,
    statusLabel: 'Done',
    priorityLabel: 'Critical',
    daysUntilDue: 7,
    isOverdue: false
  },
  {
    id: '00000005-1111-4222-8333-444444444444',
    actionId: 'ACT-1045',
    title: 'Overdue item',
    description: '',
    workspaceId: 'aaaaaaaa-1111-4222-8333-444444444444',
    workspaceTitle: 'Digital Services',
    projectId: 'bbbbbbbb-1111-4222-8333-444444444444',
    projectName: 'Campus network refresh',
    isStandalone: false,
    priority: 'low',
    status: 'overdue',
    dueDate: '2026-12-10T00:00:00.000Z',
    addedAfterBaseline: false,
    progress: 40,
    isEscalated: true,
    subItemCount: 0,
    subItemDoneCount: 0,
    createdAt: '2026-11-20T06:15:42.123Z',
    updatedAt: '2026-11-23T06:15:42.123Z',
    isDeleted: false,
    tags: [
      {
        id: 'cccccccc-1111-4222-8333-444444444444',
        name: 'audit'
      }
    ],
    canWork: true,
    canDelete: true,
    canEdit: true,
    plannedDatesFrozen: false,
    canRequestDateChange: false,
    viaProjectRole: false,
    assignees: [
      {
        userId: 'u-17',
        fullName: 'Hessa Al Mansoori',
        email: 'hessa@example.org'
      }
    ],
    escalations: [],
    statusCode: 5,
    priorityCode: 1,
    statusLabel: 'Overdue',
    priorityLabel: 'Low',
    daysUntilDue: 7,
    isOverdue: false
  },
  {
    id: '00000006-1111-4222-8333-444444444444',
    actionId: 'ACT-1046',
    title: 'Deferred item',
    description: '',
    workspaceId: 'aaaaaaaa-1111-4222-8333-444444444444',
    workspaceTitle: 'Digital Services',
    isStandalone: true,
    priority: 'medium',
    status: 'deferred',
    dueDate: '2026-12-10T00:00:00.000Z',
    addedAfterBaseline: false,
    progress: 40,
    isEscalated: false,
    subItemCount: 0,
    subItemDoneCount: 0,
    createdAt: '2026-11-20T06:15:42.123Z',
    updatedAt: '2026-11-23T06:15:42.123Z',
    isDeleted: false,
    tags: [
      {
        id: 'cccccccc-1111-4222-8333-444444444444',
        name: 'audit'
      }
    ],
    canWork: true,
    canDelete: true,
    canEdit: true,
    plannedDatesFrozen: false,
    canRequestDateChange: false,
    viaProjectRole: false,
    assignees: [
      {
        userId: 'u-17',
        fullName: 'Hessa Al Mansoori',
        email: 'hessa@example.org'
      }
    ],
    escalations: [],
    statusCode: 6,
    priorityCode: 2,
    statusLabel: 'Deferred',
    priorityLabel: 'Medium',
    daysUntilDue: 7,
    isOverdue: false
  },
  {
    id: '00000007-1111-4222-8333-444444444444',
    actionId: 'ACT-1047',
    title: 'Cancelled item',
    description: '',
    workspaceId: 'aaaaaaaa-1111-4222-8333-444444444444',
    workspaceTitle: 'Digital Services',
    projectId: 'bbbbbbbb-1111-4222-8333-444444444444',
    projectName: 'Campus network refresh',
    isStandalone: false,
    priority: 'high',
    status: 'cancelled',
    dueDate: '2026-12-10T00:00:00.000Z',
    addedAfterBaseline: false,
    progress: 40,
    isEscalated: false,
    subItemCount: 0,
    subItemDoneCount: 0,
    createdAt: '2026-11-20T06:15:42.123Z',
    updatedAt: '2026-11-23T06:15:42.123Z',
    isDeleted: false,
    tags: [
      {
        id: 'cccccccc-1111-4222-8333-444444444444',
        name: 'audit'
      }
    ],
    canWork: true,
    canDelete: true,
    canEdit: true,
    plannedDatesFrozen: false,
    canRequestDateChange: false,
    viaProjectRole: false,
    assignees: [
      {
        userId: 'u-17',
        fullName: 'Hessa Al Mansoori',
        email: 'hessa@example.org'
      }
    ],
    escalations: [],
    statusCode: 7,
    priorityCode: 3,
    statusLabel: 'Cancelled',
    priorityLabel: 'High',
    daysUntilDue: 7,
    isOverdue: false
  }
];

/** `/management` recent activity, one per status, To Do … Cancelled. */
export const API_RECENT_ACTIVITY: ReadonlyArray<Record<string, unknown>> = [
  {
    id: '00000001-1111-4222-8333-444444444444',
    actionId: 'ACT-1041',
    title: 'ToDo item',
    assigneeName: 'Hessa Al Mansoori',
    createdAt: '2026-11-20T06:15:42.123Z',
    status: 'ToDo'
  },
  {
    id: '00000002-1111-4222-8333-444444444444',
    actionId: 'ACT-1042',
    title: 'InProgress item',
    assigneeName: 'Hessa Al Mansoori',
    createdAt: '2026-11-20T06:15:42.123Z',
    status: 'InProgress'
  },
  {
    id: '00000003-1111-4222-8333-444444444444',
    actionId: 'ACT-1043',
    title: 'InReview item',
    assigneeName: 'Hessa Al Mansoori',
    createdAt: '2026-11-20T06:15:42.123Z',
    status: 'InReview'
  },
  {
    id: '00000004-1111-4222-8333-444444444444',
    actionId: 'ACT-1044',
    title: 'Done item',
    assigneeName: 'Hessa Al Mansoori',
    createdAt: '2026-11-20T06:15:42.123Z',
    status: 'Done'
  },
  {
    id: '00000005-1111-4222-8333-444444444444',
    actionId: 'ACT-1045',
    title: 'Overdue item',
    assigneeName: 'Hessa Al Mansoori',
    createdAt: '2026-11-20T06:15:42.123Z',
    status: 'Overdue'
  },
  {
    id: '00000006-1111-4222-8333-444444444444',
    actionId: 'ACT-1046',
    title: 'Deferred item',
    assigneeName: 'Hessa Al Mansoori',
    createdAt: '2026-11-20T06:15:42.123Z',
    status: 'Deferred'
  },
  {
    id: '00000007-1111-4222-8333-444444444444',
    actionId: 'ACT-1047',
    title: 'Cancelled item',
    assigneeName: 'Hessa Al Mansoori',
    createdAt: '2026-11-20T06:15:42.123Z',
    status: 'Cancelled'
  }
];

/** `GET /api/dashboard/management` (the `data` of the response). */
export const API_MANAGEMENT_DASHBOARD: Record<string, unknown> = {
  kpis: {
    totalActions: 7,
    completionRate: 14.29,
    onTimeDeliveryRate: 100,
    activeEscalations: 1,
    teamVelocity: 1,
    criticalHighCount: 3,
    inProgressCount: 1,
    overdueCount: 1
  },
  statusBreakdown: [
    {
      status: 'ToDo',
      count: 1,
      percentage: 14.29,
      color: '#3B82F6'
    },
    {
      status: 'InProgress',
      count: 1,
      percentage: 14.29,
      color: '#3B82F6'
    },
    {
      status: 'InReview',
      count: 1,
      percentage: 14.29,
      color: '#3B82F6'
    },
    {
      status: 'Done',
      count: 1,
      percentage: 14.29,
      color: '#3B82F6'
    },
    {
      status: 'Overdue',
      count: 1,
      percentage: 14.29,
      color: '#3B82F6'
    },
    {
      status: 'Deferred',
      count: 1,
      percentage: 14.29,
      color: '#3B82F6'
    },
    {
      status: 'Cancelled',
      count: 1,
      percentage: 14.29,
      color: '#3B82F6'
    }
  ],
  teamWorkload: [
    {
      userId: 'u-17',
      userName: 'Hessa Al Mansoori',
      assignedCount: 7,
      completedCount: 1,
      overdueCount: 1,
      completionPercentage: 14.29
    }
  ],
  atRiskItems: [
    {
      id: '00000005-1111-4222-8333-444444444444',
      actionId: 'ACT-1045',
      title: 'Overdue item',
      assigneeName: 'Hessa Al Mansoori',
      priority: 'Low',
      status: 'Overdue',
      dueDate: '2026-12-10T00:00:00.000Z',
      daysOverdue: 2,
      isEscalated: true,
      severityLevel: 'Critical'
    }
  ],
  recentActivity: [
    {
      id: '00000001-1111-4222-8333-444444444444',
      actionId: 'ACT-1041',
      title: 'ToDo item',
      assigneeName: 'Hessa Al Mansoori',
      createdAt: '2026-11-20T06:15:42.123Z',
      status: 'ToDo'
    },
    {
      id: '00000002-1111-4222-8333-444444444444',
      actionId: 'ACT-1042',
      title: 'InProgress item',
      assigneeName: 'Hessa Al Mansoori',
      createdAt: '2026-11-20T06:15:42.123Z',
      status: 'InProgress'
    },
    {
      id: '00000003-1111-4222-8333-444444444444',
      actionId: 'ACT-1043',
      title: 'InReview item',
      assigneeName: 'Hessa Al Mansoori',
      createdAt: '2026-11-20T06:15:42.123Z',
      status: 'InReview'
    },
    {
      id: '00000004-1111-4222-8333-444444444444',
      actionId: 'ACT-1044',
      title: 'Done item',
      assigneeName: 'Hessa Al Mansoori',
      createdAt: '2026-11-20T06:15:42.123Z',
      status: 'Done'
    },
    {
      id: '00000005-1111-4222-8333-444444444444',
      actionId: 'ACT-1045',
      title: 'Overdue item',
      assigneeName: 'Hessa Al Mansoori',
      createdAt: '2026-11-20T06:15:42.123Z',
      status: 'Overdue'
    }
  ],
  criticalActions: [
    {
      id: '00000003-1111-4222-8333-444444444444',
      actionId: 'ACT-1043',
      title: 'InReview item',
      description: '',
      workspaceId: 'aaaaaaaa-1111-4222-8333-444444444444',
      workspaceTitle: 'Digital Services',
      projectId: 'bbbbbbbb-1111-4222-8333-444444444444',
      projectName: 'Campus network refresh',
      isStandalone: false,
      priority: 'high',
      status: 'inReview',
      dueDate: '2026-12-10T00:00:00.000Z',
      addedAfterBaseline: false,
      progress: 40,
      isEscalated: false,
      subItemCount: 0,
      subItemDoneCount: 0,
      createdAt: '2026-11-20T06:15:42.123Z',
      updatedAt: '2026-11-23T06:15:42.123Z',
      isDeleted: false,
      tags: [
        {
          id: 'cccccccc-1111-4222-8333-444444444444',
          name: 'audit'
        }
      ],
      canWork: true,
      canDelete: true,
      canEdit: true,
      plannedDatesFrozen: false,
      canRequestDateChange: false,
      viaProjectRole: false,
      assignees: [
        {
          userId: 'u-17',
          fullName: 'Hessa Al Mansoori',
          email: 'hessa@example.org'
        }
      ],
      escalations: [],
      statusCode: 3,
      priorityCode: 3,
      statusLabel: 'In Review',
      priorityLabel: 'High',
      daysUntilDue: 7,
      isOverdue: false
    },
    {
      id: '00000007-1111-4222-8333-444444444444',
      actionId: 'ACT-1047',
      title: 'Cancelled item',
      description: '',
      workspaceId: 'aaaaaaaa-1111-4222-8333-444444444444',
      workspaceTitle: 'Digital Services',
      projectId: 'bbbbbbbb-1111-4222-8333-444444444444',
      projectName: 'Campus network refresh',
      isStandalone: false,
      priority: 'high',
      status: 'cancelled',
      dueDate: '2026-12-10T00:00:00.000Z',
      addedAfterBaseline: false,
      progress: 40,
      isEscalated: false,
      subItemCount: 0,
      subItemDoneCount: 0,
      createdAt: '2026-11-20T06:15:42.123Z',
      updatedAt: '2026-11-23T06:15:42.123Z',
      isDeleted: false,
      tags: [
        {
          id: 'cccccccc-1111-4222-8333-444444444444',
          name: 'audit'
        }
      ],
      canWork: true,
      canDelete: true,
      canEdit: true,
      plannedDatesFrozen: false,
      canRequestDateChange: false,
      viaProjectRole: false,
      assignees: [
        {
          userId: 'u-17',
          fullName: 'Hessa Al Mansoori',
          email: 'hessa@example.org'
        }
      ],
      escalations: [],
      statusCode: 7,
      priorityCode: 3,
      statusLabel: 'Cancelled',
      priorityLabel: 'High',
      daysUntilDue: 7,
      isOverdue: false
    }
  ]
};
