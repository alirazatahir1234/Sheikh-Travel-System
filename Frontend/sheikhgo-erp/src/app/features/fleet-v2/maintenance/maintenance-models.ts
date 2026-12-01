/*
 * SG-25 maintenance v2 — wire shapes of the api/maintenance overview / predictions / workflow / programs
 * endpoints (MaintenanceWorkflowDtos.cs). The ERP envelope interceptor unwraps ApiResponse<T>.data.
 * Money is always paired with the CurrencyCode the API returns; nothing here assumes a currency.
 */
import { PredictiveMaintenanceAlert, WorkOrderListItem, WorkOrderStatus } from '../../../core/models/maintenance.model';

export type IssueSource = 'Request' | 'Alert' | 'Schedule' | 'Prediction' | 'Inspection';
export type IssueSeverity = 'Critical' | 'High' | 'Medium' | 'Low';
export type IssueAction = 'Review' | 'CreateWorkOrder' | 'Schedule';
export type PipelineStage = 'AwaitingApproval' | 'Approved' | 'Scheduled' | 'InShop' | 'WaitingParts' | 'QaCheck' | 'Done';
export type ScheduleState = 'Upcoming' | 'DueSoon' | 'Overdue';
export type WorkOrderItemType = 'Labor' | 'Part' | 'Other';
export type TimelineKind = 'WorkOrder' | 'Request' | 'Alert' | 'Inspection' | 'Record';

export interface MaintenanceOverview {
  currencyCode: string | null;
  windowFromUtc: string;
  windowToUtc: string;
  kpis: MaintenanceOverviewKpis;
  issues: MaintenanceIssue[];
  pipeline: PipelineStageCount[];
  inShop: InShopItem[];
  dueNext7Days: DueItem[];
  spendByCategory: SpendByCategory[];
  generatedAtUtc: string;
}

export interface MaintenanceOverviewKpis {
  activeVehicles: number;
  outOfServiceNow: number;
  activeSchedulesNow: number;
  overdueSchedulesNow: number;
  dueSoonSchedulesNow: number;
  pmCompliancePctNow: number | null;
  openWorkOrdersNow: number;
  waitingPartsNow: number;
  pendingRequestsNow: number;
  spendInWindow: number;
  spendPreviousWindow: number;
  predictedNext30Days: number;
}

export interface MaintenanceIssue {
  key: string;
  source: IssueSource;
  vehicleId: number;
  vehicleName: string | null;
  vehicleRegistration: string | null;
  title: string;
  detail: string | null;
  severity: IssueSeverity;
  raisedAt: string | null;
  referenceId: number | null;
  action: IssueAction;
}

export interface PipelineStageCount { stage: PipelineStage; label: string; count: number; note: string; }

export interface InShopItem {
  workOrderId: number;
  workOrderNumber: string;
  vehicleId: number;
  vehicleName: string | null;
  vehicleRegistration: string | null;
  serviceTypeName: string | null;
  workshopName: string | null;
  status: WorkOrderStatus;
  estimatedCompletionDate: string | null;
}

export interface DueItem {
  scheduleId: number;
  vehicleId: number;
  vehicleName: string | null;
  vehicleRegistration: string | null;
  serviceTypeName: string;
  status: ScheduleState;
  nextDueDate: string | null;
  nextDueMileage: number | null;
  currentMileage: number;
}

export interface SpendByCategory { category: string; amount: number; }

export interface MaintenancePredictions {
  predictions: PredictiveMaintenanceAlert[];
  vehicles: VehicleComponentHealth[];
  coverage: PredictionSignalCoverage;
  generatedAtUtc: string;
}

export interface VehicleComponentHealth {
  vehicleId: number;
  vehicleName: string | null;
  vehicleRegistration: string | null;
  currentMileage: number;
  avgDailyKm: number | null;
  hasTracker: boolean;
  healthScore: number | null;
  oilRemainingPct: number | null;
  tireRemainingPct: number | null;
  engineRemainingPct: number | null;
  worstScheduleRemainingPct: number | null;
}

export interface PredictionSignalCoverage {
  totalVehicles: number;
  withTracker: number;
  withFuelLogsLast90Days: number;
  withServiceHistory: number;
  withOilChangeHistory: number;
}

export interface VehicleMaintenanceProfile {
  vehicleId: number;
  vehicleName: string | null;
  vehicleRegistration: string | null;
  make: string | null;
  model: string | null;
  year: number | null;
  vehicleCode: string | null;
  vehicleStatus: string;
  currentMileage: number;
  currentEngineHours: number | null;
  driverName: string | null;
  branchName: string | null;
  currencyCode: string | null;
  healthScore: number | null;
  predictions: PredictiveMaintenanceAlert[];
  schedules: VehicleSchedule[];
  openWorkOrders: WorkOrderListItem[];
  timeline: VehicleMaintenanceEvent[];
  cost: VehicleMaintenanceCost;
}

export interface VehicleSchedule {
  id: number;
  serviceTypeName: string;
  intervalType: string;
  intervalValue: number;
  lastServiceDate: string | null;
  lastServiceMileage: number | null;
  nextDueDate: string | null;
  nextDueMileage: number | null;
  nextDueEngineHours: number | null;
  status: ScheduleState;
  priority: string;
  programId: number | null;
  programName: string | null;
}

export interface VehicleMaintenanceEvent {
  kind: TimelineKind;
  title: string;
  detail: string | null;
  occurredAt: string;
  referenceId: number | null;
  amount: number | null;
  status: string | null;
}

export interface VehicleMaintenanceCost {
  lifetime: number;
  preventive: number;
  unplanned: number;
  last90Days: number;
  costPerKm: number | null;
  byCategory: SpendByCategory[];
}

export interface WorkOrderWorkflow {
  id: number;
  workOrderNumber: string;
  status: WorkOrderStatus;
  nextStatus: WorkOrderStatus | null;
  missingForNext: string[];
  approvedAt: string | null;
  approvedBy: string | null;
  startDate: string | null;
  estimatedCompletionDate: string | null;
  odometerIn: number | null;
  odometerOut: number | null;
  checkedInAt: string | null;
  qaRoadTestPassed: boolean;
  qaInvoiceAttached: boolean;
  completedAt: string | null;
  closedAt: string | null;
  vehicleMileage: number;
  currencyCode: string | null;
  items: WorkOrderItem[];
  linkedIssues: WorkOrderLinkedIssue[];
}

export interface WorkOrderItem {
  id: number;
  itemType: WorkOrderItemType;
  description: string;
  quantity: number;
  unitCost: number;
  totalCost: number;
  createdAt: string;
}

export interface WorkOrderLinkedIssue { kind: 'Request' | 'Schedule'; id: number; title: string; detail: string | null; }

export interface AddWorkOrderItem { itemType: WorkOrderItemType; description: string; quantity: number; unitCost: number; }

/** Null / omitted fields are left unchanged by the API. */
export interface UpdateWorkOrderWorkflow {
  odometerIn?: number | null;
  odometerOut?: number | null;
  startDate?: string | null;
  estimatedCompletionDate?: string | null;
  qaRoadTestPassed?: boolean | null;
  qaInvoiceAttached?: boolean | null;
}

export interface MaintenanceProgram {
  id: number;
  name: string;
  description: string | null;
  autoDraftWorkOrders: boolean;
  vehicleCount: number;
  overdueNow: number;
  dueSoonNow: number;
  compliancePctNow: number | null;
  tasks: MaintenanceProgramTask[];
}

export interface MaintenanceProgramTask {
  id: number;
  serviceTypeName: string;
  intervalKm: number | null;
  intervalDays: number | null;
  intervalEngineHours: number | null;
  priority: string;
}

export interface MaintenanceProgramVehicle {
  vehicleId: number;
  vehicleName: string | null;
  vehicleRegistration: string | null;
  nextTask: string | null;
  status: ScheduleState;
  nextDueDate: string | null;
  nextDueMileage: number | null;
  currentMileage: number;
  scheduleId: number | null;
}

export interface MaintenanceProgramDetail { program: MaintenanceProgram; vehicles: MaintenanceProgramVehicle[]; }

export interface SaveMaintenanceProgram {
  name: string;
  description: string | null;
  autoDraftWorkOrders: boolean;
  tasks: SaveMaintenanceProgramTask[];
}

export interface SaveMaintenanceProgramTask {
  serviceTypeName: string;
  intervalKm: number | null;
  intervalDays: number | null;
  intervalEngineHours: number | null;
  priority: string | null;
}

export interface AttachProgramResult { vehiclesAttached: number; schedulesCreated: number; schedulesAlreadyPresent: number; }

/* ---------- display metadata (colours from the maintenance design canvas) ---------- */

export const SOURCE_META: Record<IssueSource, { label: string; bg: string; fg: string }> = {
  Alert: { label: 'Fault / alert', bg: '#FEECEB', fg: '#B42318' },
  Prediction: { label: 'AI prediction', bg: '#EFE9FD', fg: '#5B3DB5' },
  Inspection: { label: 'Inspection', bg: '#FFF4E5', fg: '#B54708' },
  Schedule: { label: 'PM due', bg: '#EAF2FF', fg: '#175CD3' },
  Request: { label: 'Driver / staff report', bg: '#EEF1F0', fg: '#3D4A46' },
};

export const SEVERITY_META: Record<IssueSeverity, { bg: string; fg: string }> = {
  Critical: { bg: '#B42318', fg: '#FFFFFF' },
  High: { bg: '#FEECEB', fg: '#B42318' },
  Medium: { bg: '#FFF4E5', fg: '#B54708' },
  Low: { bg: '#EEF1F0', fg: '#3D4A46' },
};

export const ACTION_LABEL: Record<IssueAction, string> = { Review: 'Review', CreateWorkOrder: 'Create WO', Schedule: 'Plan service' };

/** The six visible stages of the work order stepper; WaitingParts is shown inside "In shop". */
export const WO_STAGES: { status: WorkOrderStatus; name: string; gate: string }[] = [
  { status: 'Draft', name: 'Requested', gate: 'Issue, vehicle, priority' },
  { status: 'Open', name: 'Approved', gate: 'Approved by a manager' },
  { status: 'Assigned', name: 'Scheduled', gate: 'Workshop and start time' },
  { status: 'InProgress', name: 'In shop', gate: 'Check-in odometer' },
  { status: 'Completed', name: 'QA check', gate: 'Lines posted, odometer out' },
  { status: 'Closed', name: 'Closed', gate: 'Road test, invoice' },
];

export const WO_STATUS_META: Record<WorkOrderStatus, { label: string; bg: string; fg: string }> = {
  Draft: { label: 'Requested', bg: '#EEF1F0', fg: '#3D4A46' },
  Open: { label: 'Approved', bg: '#E6F5F3', fg: '#0E3D3A' },
  Assigned: { label: 'Scheduled', bg: '#EAF2FF', fg: '#175CD3' },
  InProgress: { label: 'In shop', bg: '#EAF2FF', fg: '#175CD3' },
  WaitingParts: { label: 'Waiting parts', bg: '#FFF4E5', fg: '#B54708' },
  Completed: { label: 'QA check', bg: '#EFE9FD', fg: '#5B3DB5' },
  Closed: { label: 'Closed', bg: '#DCFCE7', fg: '#166534' },
  Cancelled: { label: 'Cancelled', bg: '#F1F5F4', fg: '#5B6B69' },
};

export function stageIndex(status: WorkOrderStatus): number {
  if (status === 'WaitingParts') return 3;
  if (status === 'Cancelled') return -1;
  return WO_STAGES.findIndex((s) => s.status === status);
}

/** Healthy 70–100 · Watch 40–69 · Act < 40 · no data. */
export function healthCell(v: number | null | undefined): { bg: string; fg: string; text: string } {
  if (v == null) return { bg: '#EEF1F0', fg: '#5B6B69', text: '—' };
  if (v >= 70) return { bg: '#D6EFE6', fg: '#0F5546', text: String(Math.round(v)) };
  if (v >= 40) return { bg: '#FDE7C7', fg: '#92400E', text: String(Math.round(v)) };
  return { bg: '#F7C9C4', fg: '#991B1B', text: String(Math.round(v)) };
}
