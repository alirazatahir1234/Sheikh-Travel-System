/**
 * Maintenance redesign (Fleet v2 · Service). Mirrors the API's Lifecycle DTOs; every wire string the API returns
 * has a union here (backend: Features/MaintenanceModule/Lifecycle).
 */

export type WorkOrderStage = 'Requested' | 'Approved' | 'Scheduled' | 'InShop' | 'QaCheck' | 'Closed' | 'Cancelled';
export type StageStepState = 'Done' | 'Current' | 'Next';
export type WorkOrderLineType = 'Labour' | 'Part';
export type WorkOrderFileKind = 'CheckIn' | 'Invoice' | 'Other';
export type WorkOrderLinkType = 'Request' | 'Schedule' | 'Inspection' | 'Prediction';
export type AttentionSource = 'FaultCode' | 'Prediction' | 'Inspection' | 'PmDue' | 'DriverReport' | 'Request';
export type AttentionSeverity = 'Critical' | 'High' | 'Medium' | 'Low';
export type AttentionAction = 'CreateWorkOrder' | 'Schedule' | 'Review' | 'Open';
export type TaskStatus = 'Upcoming' | 'DueSoon' | 'Overdue';

export interface WorkOrderStageStep { stage: WorkOrderStage; label: string; state: StageStepState; at: string | null; }
export interface WorkOrderLine {
  id: number; type: WorkOrderLineType; description: string; quantity: number; unitCost: number; amount: number;
  partId: number | null; partNumber: string | null; stockLeft: number | null; technicianName: string | null; createdAt: string;
}
export interface WorkOrderFile { id: number; kind: WorkOrderFileKind; fileName: string; url: string; uploadedAt: string; }
export interface WorkOrderLink { id: number; type: WorkOrderLinkType; refId: number; title: string; detail: string | null; }
export interface AffectedTrip { tripId: number; tripNumber: string; tripName: string; plannedStart: string; plannedEnd: string | null; driverName: string | null; }
export interface WorkOrderActivity { at: string; actor: string; action: string; detail: string | null; }

export interface WorkOrderBoard {
  id: number; workOrderNumber: string; stage: WorkOrderStage; priority: string | null; maintenanceType: string | null;
  vehicleId: number; plate: string; vehicleName: string | null; model: string | null; currentMileage: number;
  requestId: number | null; requestNumber: string | null; serviceTypeName: string | null; notes: string | null;
  currencyCode: string;
  estimateLabour: number; estimateParts: number; estimateTotal: number;
  labourTotal: number; partsTotal: number; total: number;
  approvalLimit: number | null; needsSecondApproval: boolean;
  approvedByName: string | null; approvedAt: string | null; secondApprovedByName: string | null; secondApprovedAt: string | null;
  workshopId: number | null; workshopName: string | null; technicianId: number | null; technicianName: string | null;
  slotStart: string | null; slotEnd: string | null; odometerIn: number | null; odometerOut: number | null;
  waitingParts: boolean; tripsAcknowledged: boolean; roadTestPassed: boolean; workChecked: boolean;
  steps: WorkOrderStageStep[]; nextStage: WorkOrderStage | null; missingForNext: string[]; previousStage: WorkOrderStage | null; canCancel: boolean;
  lines: WorkOrderLine[]; files: WorkOrderFile[]; links: WorkOrderLink[]; tripsInSlot: AffectedTrip[]; activity: WorkOrderActivity[];
  createdAt: string; closedAt: string | null; cancelReason: string | null;
}

/** A partial update: leave a field out to keep it. */
export interface WorkOrderPlanPatch {
  workshopId?: number; technicianId?: number; slotStart?: string; slotEnd?: string;
  odometerIn?: number; odometerOut?: number; waitingParts?: boolean; tripsAcknowledged?: boolean;
  estimateLabour?: number; estimateParts?: number; priority?: string; notes?: string;
  roadTestPassed?: boolean; workChecked?: boolean;
}

export interface NewWorkOrderLine { type: WorkOrderLineType; description?: string | null; quantity: number; unitCost?: number | null; partId?: number | null; technicianName?: string | null; }

export interface AttentionItem {
  key: string; source: AttentionSource; vehicleId: number; plate: string; model: string | null;
  title: string; detail: string | null; severity: AttentionSeverity; raisedAt: string;
  action: AttentionAction; referenceId: number | null; workOrderId: number | null;
}
export interface CommandCenterKpis {
  totalVehicles: number; uptimePct30d: number | null; outOfService: number; outOfServiceNote: string | null;
  pmCompliancePct: number | null; pmOverdue: number; pmDueSoon: number; openWorkOrders: number; waitingParts: number;
  spendThisMonth: number; monthlyBudget: number | null; costPerKm90d: number | null;
}
export interface WorkshopNow { workOrderId: number; workOrderNumber: string; vehicleId: number; plate: string; model: string | null; serviceTypeName: string | null; workshopName: string | null; stage: WorkOrderStage; waitingParts: boolean; slotEnd: string | null; }
export interface DueTask { scheduleId: number; vehicleId: number; plate: string; task: string; status: TaskStatus; dueText: string; dueDate: string | null; dueKm: number | null; openWorkOrderId: number | null; }
export interface SpendBySystem { name: string; amount: number; }
export interface PipelineStage { stage: WorkOrderStage; label: string; count: number; }
export interface CommandCenter {
  currencyCode: string; kpis: CommandCenterKpis; attention: AttentionItem[]; inWorkshop: WorkshopNow[]; dueSoon: DueTask[];
  spendBySystem: SpendBySystem[]; pipeline: PipelineStage[]; closedThisMonth: number; closedThisMonthAmount: number;
}

export interface MaintenanceSettings { currencyCode: string; approvalLimit: number | null; monthlyBudget: number | null; autoDraftWorkOrders: boolean; }

export interface ProgramTask { id: number; name: string; everyKm: number | null; everyMonths: number | null; everyEngineHours: number | null; dueSoonKm: number | null; dueSoonDays: number | null; partsKit: string | null; note: string | null; }
export interface ProgramVehicle { vehicleId: number; plate: string; model: string | null; nextTask: string | null; status: TaskStatus; dueText: string; progressPct: number; scheduleId: number | null; openWorkOrderId: number | null; }
export interface ProgramSummary { id: number; name: string; description: string | null; taskCount: number; vehicleCount: number; compliancePct: number | null; dueSoonCount: number; overdueCount: number; }
export interface ProgramDetail { id: number; name: string; description: string | null; compliancePct: number | null; tasks: ProgramTask[]; vehicles: ProgramVehicle[]; }
export interface SaveProgramTask { id?: number | null; name: string; everyKm?: number | null; everyMonths?: number | null; everyEngineHours?: number | null; dueSoonKm?: number | null; dueSoonDays?: number | null; partsKit?: string | null; note?: string | null; }
export interface SaveProgram { name: string; description?: string | null; tasks: SaveProgramTask[]; }

/** Existing list endpoints the new screens reuse. */
export interface WorkOrderListItem {
  id: number; workOrderNumber: string; vehicleId: number; vehicleName: string | null; vehicleRegistration: string | null;
  serviceTypeName: string | null; status: WorkOrderStage; priority: string | null; maintenanceType: string | null;
  laborCost: number; partsCost: number; totalCost: number; estimatedLaborCost: number; estimatedPartsCost: number;
  workshopName: string | null; technicianName: string | null; startDate: string | null; estimatedCompletionDate: string | null;
  completedAt: string | null; createdAt: string; currencyCode: string | null; waitingParts: boolean;
}
export type RequestStatus = 'Open' | 'PendingApproval' | 'Approved' | 'InProgress' | 'Rejected' | 'Converted' | 'Completed' | 'Cancelled';
export interface MaintenanceRequestItem {
  id: number; requestNumber: string; vehicleId: number; vehicleName: string | null; vehicleRegistration: string | null;
  driverId: number | null; driverName: string | null; requestDate: string; requestType: string; priority: string;
  issueCategory: string; description: string; status: RequestStatus; workOrderId: number | null; createdAt: string;
  odometerKm: number | null; rejectionReason: string | null;
}
export interface Paged<T> { items: T[]; totalCount: number; page: number; pageSize: number; }
export interface VehicleOption { vehicleId: number; name: string; registrationNumber: string | null; vehicleCode: string | null; }
export interface WorkshopOption { id: number; name: string; isActive: boolean; }
export interface TechnicianOption { id: number; fullName: string; workshopId: number | null; }
export interface PartOption { id: number; partNumber: string; partName: string; unitCost: number; stockQuantity: number; isOutOfStock: boolean; }

/** A stage move that a gate refused: the message and the missing items, shown as they are. */
export interface GateRefusal { message: string; missing: string[]; }

// ── AI predictions & vehicle health (phase 2; backend Features/MaintenanceModule/Predictions) ──

export type PredictionComponent = 'Engine' | 'Battery' | 'Brakes' | 'Tyres' | 'Cooling' | 'Oil' | 'AC';
export type InsightKind = 'IntervalTuning' | 'DriverLink' | 'RepairOrReplace';
export type CoverageSignal = 'Driving' | 'Voltage' | 'Obd' | 'History';
export type TimelineKind = 'WorkOrder' | 'Fault' | 'Inspection' | 'Prediction' | 'Alert';
export type ComplianceStatus = 'Valid' | 'Expiring' | 'Expired';
export type FeedbackVerdict = 'Inaccurate' | 'Confirmed';

export interface PredictionEvidence { label: string; note: string; series: (number | null)[]; }
export interface Prediction {
  key: string; vehicleId: number; plate: string; model: string | null; component: PredictionComponent; part: string;
  severity: AttentionSeverity; headline: string; window: string; windowFromDays: number | null; windowToDays: number | null;
  confidence: number; ifIgnored: string; remaining: string; lifePct: number; evidence: PredictionEvidence[];
  action: string; bundle: string | null; costNow: number | null; costIfFails: number | null;
}
export interface HeatCell { component: PredictionComponent; health: number | null; }
export interface HeatRow { vehicleId: number; plate: string; model: string | null; score: number | null; cells: HeatCell[]; }
export interface PredictionInsight { kind: InsightKind; vehicleId: number; plate: string; title: string; detail: string; }
export interface SignalCoverage { signal: CoverageSignal; label: string; vehicles: number; total: number; }
export interface FleetPredictions { currencyCode: string; coverage: SignalCoverage[]; predictions: Prediction[]; heatmap: HeatRow[]; insights: PredictionInsight[]; }

export interface ComponentLife { component: PredictionComponent; health: number | null; note: string; }
export interface TimelineItem { at: string; kind: TimelineKind; title: string; detail: string | null; workOrderId: number | null; }
export interface VehicleTask { scheduleId: number; task: string; every: string; lastDone: string; nextDue: string; status: TaskStatus; openWorkOrderId: number | null; }
export interface CostSummary { total: number; preventive: number; unplanned: number; last90Days: number; bySystem: SpendBySystem[]; }
export interface ComplianceItem { name: string; expiresOn: string | null; status: ComplianceStatus; }
export interface VehicleProfile { warrantyUntil: string | null; warrantyKm: number | null; resaleValue: number | null; }
export interface VehicleHealth {
  vehicleId: number; plate: string; model: string | null; vehicleCode: string | null; branchName: string | null; driverName: string | null;
  odometer: number; engineHours: number; kmPerDay: number | null; costPerKm: number | null; currencyCode: string; score: number | null;
  serviceOverdue: boolean; outOfService: boolean; programName: string | null;
  components: ComponentLife[]; predictions: Prediction[]; timeline: TimelineItem[]; tasks: VehicleTask[];
  cost: CostSummary; profile: VehicleProfile; compliance: ComplianceItem[];
}
