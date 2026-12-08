/**
 * Responses as the API serialises them (WO-2026-11, 2026-12-03; regenerated 2026-12-08 for WO-2026-12 F-5): generated from the DTOs
 * (`ActionItemResponseDto`, `RecentActivityDto`, `ManagementDashboardDto` and the others below) with the API's own
 * JSON options — camelCase enum strings (`status: 'deferred'`, the number in `statusCode`),
 * dates as `yyyy-MM-ddTHH:mm:ss.fffZ`, null properties left out. `/management`'s recent
 * activity and at-risk rows send the PascalCase name (`'InProgress'`).
 *
 * Use these in specs instead of hand-written objects.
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
    source: 'manual',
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
    sourceCode: 0,
    statusLabel: 'To Do',
    priorityLabel: 'Low',
    sourceLabel: 'Manual',
    daysUntilDue: 2,
    isOpen: true,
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
    source: 'manual',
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
    sourceCode: 0,
    statusLabel: 'In Progress',
    priorityLabel: 'Medium',
    sourceLabel: 'Manual',
    daysUntilDue: 2,
    isOpen: true,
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
    source: 'manual',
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
    sourceCode: 0,
    statusLabel: 'In Review',
    priorityLabel: 'High',
    sourceLabel: 'Manual',
    daysUntilDue: 2,
    isOpen: true,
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
    source: 'manual',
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
    sourceCode: 0,
    statusLabel: 'Done',
    priorityLabel: 'Critical',
    sourceLabel: 'Manual',
    daysUntilDue: 2,
    isOpen: false,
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
    source: 'manual',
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
    sourceCode: 0,
    statusLabel: 'Overdue',
    priorityLabel: 'Low',
    sourceLabel: 'Manual',
    daysUntilDue: 2,
    isOpen: true,
    isOverdue: true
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
    source: 'manual',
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
    sourceCode: 0,
    statusLabel: 'Deferred',
    priorityLabel: 'Medium',
    sourceLabel: 'Manual',
    daysUntilDue: 2,
    isOpen: false,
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
    source: 'manual',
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
    sourceCode: 0,
    statusLabel: 'Cancelled',
    priorityLabel: 'High',
    sourceLabel: 'Manual',
    daysUntilDue: 2,
    isOpen: false,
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
      source: 'manual',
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
      sourceCode: 0,
      statusLabel: 'In Review',
      priorityLabel: 'High',
      sourceLabel: 'Manual',
      daysUntilDue: 2,
      isOpen: true,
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
      source: 'manual',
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
      sourceCode: 0,
      statusLabel: 'Cancelled',
      priorityLabel: 'High',
      sourceLabel: 'Manual',
      daysUntilDue: 2,
      isOpen: false,
      isOverdue: false
    }
  ]
};

/** One milestone per status, Not Started … Cancelled (the API has no numeric code for it). */
export const API_MILESTONES: ReadonlyArray<Record<string, unknown>> = [
  {
    id: 'dddddddd-1111-4222-8333-444444444441',
    milestoneCode: 'MS-001',
    name: 'NotStarted milestone',
    projectId: 'bbbbbbbb-1111-4222-8333-444444444444',
    sequenceOrder: 1,
    plannedStartDate: '2026-12-01T00:00:00.000Z',
    plannedDueDate: '2026-12-10T00:00:00.000Z',
    isDeadlineFixed: false,
    phaseLabel: 'No phase',
    isGeneral: false,
    isGate: false,
    isKeyMilestone: false,
    canDelete: true,
    status: 'notStarted',
    completionPercentage: 0,
    addedAfterBaseline: false,
    createdAt: '2026-11-20T06:15:42.123Z',
    statusLabel: 'Not Started'
  },
  {
    id: 'dddddddd-1111-4222-8333-444444444442',
    milestoneCode: 'MS-002',
    name: 'InProgress milestone',
    projectId: 'bbbbbbbb-1111-4222-8333-444444444444',
    sequenceOrder: 2,
    plannedStartDate: '2026-12-01T00:00:00.000Z',
    plannedDueDate: '2026-12-10T00:00:00.000Z',
    isDeadlineFixed: false,
    phase: 'initiation',
    phaseLabel: 'Initiation',
    isGeneral: false,
    isGate: false,
    isKeyMilestone: false,
    canDelete: true,
    status: 'inProgress',
    completionPercentage: 0,
    addedAfterBaseline: false,
    createdAt: '2026-11-20T06:15:42.123Z',
    statusLabel: 'In Progress'
  },
  {
    id: 'dddddddd-1111-4222-8333-444444444443',
    milestoneCode: 'MS-003',
    name: 'Completed milestone',
    projectId: 'bbbbbbbb-1111-4222-8333-444444444444',
    sequenceOrder: 3,
    plannedStartDate: '2026-12-01T00:00:00.000Z',
    plannedDueDate: '2026-12-10T00:00:00.000Z',
    isDeadlineFixed: false,
    phase: 'planning',
    phaseLabel: 'Planning',
    isGeneral: false,
    isGate: false,
    isKeyMilestone: false,
    canDelete: true,
    status: 'completed',
    completionPercentage: 0,
    addedAfterBaseline: false,
    createdAt: '2026-11-20T06:15:42.123Z',
    statusLabel: 'Completed'
  },
  {
    id: 'dddddddd-1111-4222-8333-444444444444',
    milestoneCode: 'MS-004',
    name: 'Delayed milestone',
    projectId: 'bbbbbbbb-1111-4222-8333-444444444444',
    sequenceOrder: 4,
    plannedStartDate: '2026-12-01T00:00:00.000Z',
    plannedDueDate: '2026-12-10T00:00:00.000Z',
    isDeadlineFixed: false,
    phase: 'execution',
    phaseLabel: 'Execution',
    isGeneral: false,
    isGate: false,
    isKeyMilestone: false,
    canDelete: true,
    status: 'delayed',
    completionPercentage: 0,
    addedAfterBaseline: false,
    createdAt: '2026-11-20T06:15:42.123Z',
    statusLabel: 'Delayed'
  },
  {
    id: 'dddddddd-1111-4222-8333-444444444445',
    milestoneCode: 'MS-005',
    name: 'Cancelled milestone',
    projectId: 'bbbbbbbb-1111-4222-8333-444444444444',
    sequenceOrder: 5,
    plannedStartDate: '2026-12-01T00:00:00.000Z',
    plannedDueDate: '2026-12-10T00:00:00.000Z',
    isDeadlineFixed: false,
    phase: 'monitoringAndControlling',
    phaseLabel: 'Monitoring & Controlling',
    isGeneral: false,
    isGate: false,
    isKeyMilestone: false,
    canDelete: true,
    status: 'cancelled',
    completionPercentage: 0,
    addedAfterBaseline: false,
    createdAt: '2026-11-20T06:15:42.123Z',
    statusLabel: 'Cancelled'
  }
];

/** A pending status-change request, In Progress → Deferred (`WorkflowRequestResponseDto`: C# enum names). */
export const API_STATUS_CHANGE_REQUEST: Record<string, unknown> = {
  id: 'eeeeeeee-1111-4222-8333-444444444444',
  actionItemId: '00000002-1111-4222-8333-444444444444',
  actionItemCode: 'ACT-1042',
  actionItemTitle: 'InProgress item',
  requestType: 'StatusChangeRequest',
  status: 'Pending',
  requestedByUserId: 'u-17',
  requestedByDisplayName: 'Hessa Al Mansoori',
  requestedNewStatus: 'Deferred',
  currentStatus: 'InProgress',
  reason: 'Waiting for the vendor',
  createdAt: '2026-11-20T06:15:42.123Z'
};

/** `GET /api/kpi-actuals/grid`: Q1 approved, Q2 pending approval, Q3 a draft, Q4 nothing yet. */
export const API_KPI_ACTUAL_GRID: Record<string, unknown> = {
  kpiId: 'ffffffff-3333-4222-8333-444444444444',
  kpiTargetId: 'ffffffff-2222-4222-8333-444444444444',
  kpiName: 'Service uptime',
  periodType: 'quarter',
  periodTypeName: 'Quarter',
  year: 2026,
  rows: [
    {
      periodType: 'quarter',
      periodIndex: 1,
      year: 2026,
      periodLabel: 'Q1',
      targetValue: 99,
      direction: 'higherIsBetter',
      current: {
        id: 'ffffffff-1111-4222-8333-444444444441',
        kpiTargetId: 'ffffffff-2222-4222-8333-444444444444',
        kpiId: 'ffffffff-3333-4222-8333-444444444444',
        kpiName: 'Service uptime',
        strategicObjectiveId: '00000000-0000-0000-0000-000000000000',
        orgUnitId: '00000000-0000-0000-0000-000000000000',
        orgUnitName: 'Digital Services',
        periodType: 'quarter',
        periodTypeName: 'Quarter',
        periodIndex: 1,
        year: 2026,
        periodLabel: 'Q1',
        actualValue: 97.5,
        targetValue: 99,
        direction: 'higherIsBetter',
        directionName: 'HigherIsBetter',
        achievementPercent: 98.48,
        status: 'approved',
        statusName: 'Approved',
        submittedByDisplayName: 'Hessa Al Mansoori',
        createdAtUtc: '2026-11-20T06:15:42.123Z',
        documentCount: 0
      },
      periodEndUtc: '2026-03-28T00:00:00.000Z',
      periodHasEnded: true
    },
    {
      periodType: 'quarter',
      periodIndex: 2,
      year: 2026,
      periodLabel: 'Q2',
      targetValue: 99,
      direction: 'higherIsBetter',
      current: {
        id: 'ffffffff-1111-4222-8333-444444444442',
        kpiTargetId: 'ffffffff-2222-4222-8333-444444444444',
        kpiId: 'ffffffff-3333-4222-8333-444444444444',
        kpiName: 'Service uptime',
        strategicObjectiveId: '00000000-0000-0000-0000-000000000000',
        orgUnitId: '00000000-0000-0000-0000-000000000000',
        orgUnitName: 'Digital Services',
        periodType: 'quarter',
        periodTypeName: 'Quarter',
        periodIndex: 2,
        year: 2026,
        periodLabel: 'Q2',
        actualValue: 97.5,
        targetValue: 99,
        direction: 'higherIsBetter',
        directionName: 'HigherIsBetter',
        achievementPercent: 98.48,
        status: 'pendingApproval',
        statusName: 'PendingApproval',
        submittedByDisplayName: 'Hessa Al Mansoori',
        createdAtUtc: '2026-11-20T06:15:42.123Z',
        documentCount: 0
      },
      periodEndUtc: '2026-06-28T00:00:00.000Z',
      periodHasEnded: true
    },
    {
      periodType: 'quarter',
      periodIndex: 3,
      year: 2026,
      periodLabel: 'Q3',
      targetValue: 99,
      direction: 'higherIsBetter',
      current: {
        id: 'ffffffff-1111-4222-8333-444444444443',
        kpiTargetId: 'ffffffff-2222-4222-8333-444444444444',
        kpiId: 'ffffffff-3333-4222-8333-444444444444',
        kpiName: 'Service uptime',
        strategicObjectiveId: '00000000-0000-0000-0000-000000000000',
        orgUnitId: '00000000-0000-0000-0000-000000000000',
        orgUnitName: 'Digital Services',
        periodType: 'quarter',
        periodTypeName: 'Quarter',
        periodIndex: 3,
        year: 2026,
        periodLabel: 'Q3',
        actualValue: 97.5,
        targetValue: 99,
        direction: 'higherIsBetter',
        directionName: 'HigherIsBetter',
        achievementPercent: 98.48,
        status: 'draft',
        statusName: 'Draft',
        createdAtUtc: '2026-11-20T06:15:42.123Z',
        documentCount: 0
      },
      periodEndUtc: '2026-09-28T00:00:00.000Z',
      periodHasEnded: true
    },
    {
      periodType: 'quarter',
      periodIndex: 4,
      year: 2026,
      periodLabel: 'Q4',
      targetValue: 99,
      direction: 'higherIsBetter',
      periodEndUtc: '2026-12-28T00:00:00.000Z',
      periodHasEnded: false
    }
  ]
};

/** Strategic-plan approval requests: pending (initial), approved (revision), rejected (initial). */
export const API_PLAN_APPROVAL_REQUESTS: ReadonlyArray<Record<string, unknown>> = [
  {
    id: '99999999-1111-4222-8333-444444444441',
    strategicPlanId: '99999999-2222-4222-8333-444444444444',
    planName: 'Digital 2026',
    orgUnitId: '00000000-0000-0000-0000-000000000000',
    orgUnitName: 'Digital Services',
    requestType: 'initial',
    requestTypeName: 'Initial',
    status: 'pending',
    statusName: 'Pending',
    requestedByUserId: 'u-17',
    requestedByDisplayName: 'Hessa Al Mansoori',
    justification: 'Ready for review',
    createdAt: '2026-11-20T06:15:42.123Z',
    level: 1,
    totalLevels: 2
  },
  {
    id: '99999999-1111-4222-8333-444444444442',
    strategicPlanId: '99999999-2222-4222-8333-444444444444',
    planName: 'Digital 2026',
    orgUnitId: '00000000-0000-0000-0000-000000000000',
    orgUnitName: 'Digital Services',
    requestType: 'revision',
    requestTypeName: 'Revision',
    status: 'approved',
    statusName: 'Approved',
    requestedByUserId: 'u-17',
    requestedByDisplayName: 'Hessa Al Mansoori',
    justification: 'Ready for review',
    createdAt: '2026-11-20T06:15:42.123Z',
    level: 1,
    totalLevels: 2
  },
  {
    id: '99999999-1111-4222-8333-444444444443',
    strategicPlanId: '99999999-2222-4222-8333-444444444444',
    planName: 'Digital 2026',
    orgUnitId: '00000000-0000-0000-0000-000000000000',
    orgUnitName: 'Digital Services',
    requestType: 'initial',
    requestTypeName: 'Initial',
    status: 'rejected',
    statusName: 'Rejected',
    requestedByUserId: 'u-17',
    requestedByDisplayName: 'Hessa Al Mansoori',
    justification: 'Ready for review',
    createdAt: '2026-11-20T06:15:42.123Z',
    level: 1,
    totalLevels: 2
  }
];
