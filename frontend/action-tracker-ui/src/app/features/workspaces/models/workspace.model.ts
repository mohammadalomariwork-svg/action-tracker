/**
 * Represents a single admin user assigned to a workspace.
 */
export interface WorkspaceAdmin {
  /** The AspNetUsers.Id of the admin user. */
  userId: string;
  /** Display name of the admin user. */
  userName: string;
  /** Email address of the admin user. */
  email: string;
  /** Name of the organisation unit the admin belongs to. */
  orgUnitName: string;
}

/**
 * Represents a regular user assigned to a workspace.
 */
export interface WorkspaceMember {
  /** The AspNetUsers.Id of the member. */
  userId: string;
  /** Display name of the member. */
  userName: string;
  /** Email address of the member. */
  email: string;
  /** Name of the org unit the member belongs to. */
  orgUnitName: string;
  /** UTC timestamp when the user was added to the workspace. */
  addedAt: string;
}

/**
 * A user eligible to be selected as Project Manager in a workspace.
 * Drives the PM dropdown on the project create/edit form.
 */
export interface WorkspaceProjectManager {
  userId: string;
  userName: string;
  email: string;
  orgUnitName: string;
  addedAt: string;
}

/**
 * One entry in a workspace's sequential strategic-project approver chain.
 */
export interface WorkspaceStrategicProjectApprover {
  userId: string;
  userName: string;
  email: string;
  orgUnitName: string;
  /** 1-based position in the chain. */
  order: number;
  addedAt: string;
}

/**
 * Full workspace representation returned from GET /api/workspaces/{id}.
 */
export interface Workspace {
  /** Primary key of the workspace. */
  id: string;
  /** Human-readable title of the workspace. */
  title: string;
  /** Name of the organisational unit this workspace belongs to. */
  organizationUnit: string;
  /** ID of the organisational unit (for access scoping). */
  orgUnitId?: string;
  /**
   * WO-2026-15 ST-1 / ST-2: every strategic plan linked to this workspace (active and archived), in link order.
   * The API's deprecated single `strategicPlanId` / `strategicPlanName` are left out of this model on purpose:
   * nothing reads them since ST-2.
   */
  strategicPlans: WorkspaceStrategicPlan[];
  /** All admin users assigned to this workspace. */
  admins: WorkspaceAdmin[];
  /** Regular members assigned to this workspace. */
  members: WorkspaceMember[];
  /** Users eligible to be picked as Project Manager in this workspace. */
  projectManagers: WorkspaceProjectManager[];
  /** Sequential approver chain for strategic projects in this workspace. */
  strategicProjectApprovers: WorkspaceStrategicProjectApprover[];
  /** Whether the workspace is currently active. */
  isActive: boolean;
  /** Private workspaces are visible only to their admins and members. */
  isPrivate: boolean;
  /** UTC timestamp when the workspace was created. */
  createdAt: Date;
  /** UTC timestamp of the most recent update, absent if never updated. */
  updatedAt?: Date;
  /**
   * WO-2026-11 P-2b: the caller may change this workspace's settings — an admin of it
   * or the Admin role (`Workspaces.Edit` / `Delete` needed on top).
   */
  canManageSettings?: boolean;
  /** WO-2026-11 P-2b (B2): the caller may create a project here (`Projects.Create` on top). */
  canCreateProjects?: boolean;
  /** WO-2026-11 P-2b (B2): the caller may add a standalone action item here (`ActionItems.Create` on top). */
  canCreateActionItems?: boolean;
}

/**
 * Lightweight workspace item used in list views.
 */
export interface WorkspaceListAdmin {
  name: string;
  department: string;
}

export interface WorkspaceList {
  id: string;
  title: string;
  organizationUnit: string;
  orgUnitId?: string;
  adminUserNames: string;
  isActive: boolean;
  isPrivate: boolean;
  createdAt: string;
  projectCount: number;
  milestoneCount: number;
  actionItemCount: number;
  openActionItemCount: number;
  /** WO-2026-11 P-2b: the caller may change this workspace's settings (an admin of it or the Admin role). */
  canManageSettings?: boolean;
  admins: WorkspaceListAdmin[];
}

export interface WorkspaceStats {
  totalProjects: number;
  strategicProjects: number;
  baselinedProjects: number;
  nonBaselinedProjects: number;
  projectCompletionRate: number;
  projectOnTimeDeliveryRate: number;
  totalActionItems: number;
  standaloneActionItems: number;
  escalatedActionItems: number;
  standaloneCompletionRate: number;
  standaloneOnTimeDeliveryRate: number;
}

export interface WorkspaceSummary {
  totalWorkspaces: number;
  activeWorkspaces: number;
  strategicProjects: number;
  operationalProjects: number;
  standaloneActionItems: number;
  projectActionItems: number;
  strategicActionItems: number;
  projectCompletionRate: number;
  projectOnTimeDeliveryRate: number;
  standaloneCompletionRate: number;
  standaloneOnTimeDeliveryRate: number;
  /** WO-2026-16 SW-2b: the caller may create a top-level workspace (the Admin and PMO Head roles); left out otherwise. */
  canCreateTopLevelWorkspace?: boolean | null;
}

/**
 * Payload sent to POST /api/workspaces to create a new workspace.
 */
export interface CreateWorkspace {
  /** Human-readable title for the new workspace. */
  title: string;
  /** Name of the organisational unit the workspace belongs to. */
  organizationUnit: string;
  /** ID of the organisational unit (for access scoping). */
  orgUnitId?: string;
  /** One or more admin users to assign (at least one required). */
  admins: WorkspaceAdmin[];
  /** Restrict visibility to the workspace's admins and members. */
  isPrivate?: boolean;
}

/**
 * Payload sent to PUT /api/workspaces/{id} to update an existing workspace.
 */
export interface UpdateWorkspace {
  /** Primary key of the workspace to update — must match the route id. */
  id: string;
  /** Updated title of the workspace. */
  title: string;
  /** Updated organisational unit name. */
  organizationUnit: string;
  /** ID of the organisational unit (for access scoping). */
  orgUnitId?: string;
  /** Replacement admin user list (replaces the entire existing list). */
  admins: WorkspaceAdmin[];
  /** Set to `false` to deactivate the workspace. */
  isActive: boolean;
  /** Restrict visibility to admins and members. Omit to keep the current setting. */
  isPrivate?: boolean;
}

/**
 * Lightweight strategic plan item returned by GET /api/workspaces/strategic-plans.
 */
export interface StrategicPlanDropdownItem {
  id: string;
  name: string;
  orgUnitId: string;
  orgUnitName: string;
  startYear: number;
  endYear: number;
  /** The C# name, as on `WorkspaceStrategicPlan.status`. */
  status: StrategicPlanStatusName;
}

/** Payload for POST /api/workspaces/{id}/members. */
export interface AddWorkspaceMember {
  userId: string;
  userName: string;
}

/** Server response for POST /api/workspaces/{id}/members/from-org-unit. */
export interface AddMembersFromOrgUnitResult {
  added: WorkspaceMember[];
  skippedAlreadyMembers: number;
  totalUsersInOrgUnit: number;
}

/** Payload for POST /api/workspaces/{id}/project-managers. */
export interface AddWorkspaceProjectManager {
  userId: string;
  userName: string;
}

/** Payload for POST /api/workspaces/{id}/strategic-project-approvers. */
export interface AddWorkspaceStrategicProjectApprover {
  userId: string;
  userName: string;
}

/** Payload for PUT /api/workspaces/{id}/strategic-project-approvers/reorder. */
export interface ReorderWorkspaceStrategicProjectApprovers {
  userIds: string[];
}

/** A strategic plan's status as the workspace routes send it — the C# name (`StrategicPlanStatus.ToString()`). */
export type StrategicPlanStatusName = 'Draft' | 'PendingApproval' | 'Approved' | 'Archived';

/**
 * WO-2026-15 ST-1: one strategic plan linked to a workspace — the items of `GET /api/workspaces/{id}/strategies`,
 * of `PUT …/strategies`' answer and of `Workspace.strategicPlans`.
 */
export interface WorkspaceStrategicPlan {
  strategicPlanId: string;
  name: string;
  orgUnitId: string;
  orgUnitName: string;
  startYear: number;
  endYear: number;
  status: StrategicPlanStatusName;
  /** Status Archived (Q14): its objectives are not offered to projects, and a new link to it is refused. */
  isArchived: boolean;
  linkedAt: string;
  /** Live projects of this workspace whose strategic objective belongs to this plan. */
  projectCount: number;
}

/** Payload for PUT /api/workspaces/{id}/strategies — the full list; the workspace's shown links become exactly it. */
export interface SetWorkspaceStrategies {
  strategicPlanIds: string[];
}

/**
 * Lightweight org unit item returned by GET /api/workspaces/org-units.
 */
export interface OrgUnitDropdownItem {
  /** Org unit ID (Guid as string). */
  id: string;
  /** Display name of the org unit. */
  name: string;
  /** Auto-generated short code, e.g. "OC-1". */
  code?: string;
  /** Hierarchy depth — 1 for root, 2 for children, etc. */
  level: number;
}

/**
 * Lightweight user item returned by GET /api/workspaces/active-users.
 */
export interface UserDropdownItem {
  /** AspNetUsers.Id of the user. */
  id: string;
  /** Display name shown in the dropdown. */
  displayName: string;
  /** Email — searchable in the multi-select dropdown. */
  email?: string;
  /** Org unit name — shown as the dropdown subtitle. */
  orgUnitName?: string;
}
