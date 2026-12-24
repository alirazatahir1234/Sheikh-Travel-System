/** Goods transport (api/cargo): bilties, loads and where the goods are. A package is where its vehicle is. */

export type BiltyStatus = 'Waiting' | 'OnTheWay' | 'Delivered' | 'Cancelled';
/** Who pays the freight: the receiver on delivery, the sender now, or the sender's monthly account. */
export type FreightTerm = 'ToPay' | 'Paid' | 'OnAccount';
export type BiltyEventType = 'Created' | 'Edited' | 'Loaded' | 'Left' | 'Reached' | 'Unloaded' | 'Delivered' | 'Cancelled';

export interface CargoCompanyDefaults { country: string | null; currencyCode: string | null; }

export interface CargoParty {
  id: number; name: string; phone: string | null; city: string; address: string | null; ntn: string | null;
  latitude: number | null; longitude: number | null;
}

export type CargoPartyInput = Omit<CargoParty, 'id'>;

/** A place where this company took goods off a vehicle before. */
export interface CargoPlace { place: string; latitude: number | null; longitude: number | null; }

export interface CargoPosition {
  latitude: number; longitude: number; speedKmh: number; heading: number | null; ignition: boolean | null;
  address: string | null;
  /** When the tracker took this position, not when it last spoke. */
  fixAt: string;
  stoppedSince: string | null;
}

export interface BiltyListItem {
  id: number; biltyNo: string; status: BiltyStatus; createdAt: string;
  originCity: string; destinationCity: string; currentPlace: string; senderName: string; receiverName: string;
  goods: string; packing: string; packageCount: number; weightKg: number;
  freight: number; currencyCode: string; paymentTerm: FreightTerm; deliveredAt: string | null;
  loadId: number | null; vehiclePlate: string | null; hasLeft: boolean; expectedAt: string | null;
}

export interface BiltyPage { items: BiltyListItem[]; totalCount: number; page: number; pageSize: number; }

/** The last `days` days and every older bilty not delivered yet. */
export interface BiltySummary { days: number; all: number; waiting: number; onTheWay: number; delivered: number; cancelled: number; }

export interface BiltyEvent {
  id: number; eventType: BiltyEventType; place: string | null; vehiclePlate: string | null; packageCount: number | null;
  note: string | null; occurredAt: string;
}

export interface BiltyMovement {
  loadId: number; vehiclePlate: string; driverName: string | null; fromPlace: string; toPlace: string | null;
  loadedAt: string; unloadedAt: string | null; isDelivery: boolean; packages: number;
}

export interface CargoCompany { name: string; phone: string | null; address: string | null; taxNumber: string | null; }

export interface BiltyVehicle {
  loadId: number; vehicleId: number; vehiclePlate: string; vehicleType: string | null; driverName: string | null; driverPhone: string | null;
  hasLeft: boolean; position: CargoPosition | null; kmLeft: number | null; expectedAt: string | null;
}

export interface BiltyDetail {
  id: number; biltyNo: string; publicCode: string; status: BiltyStatus; createdAt: string;
  senderPartyId: number | null; senderName: string; senderPhone: string | null; senderNtn: string | null;
  originCity: string; originAddress: string | null; originLatitude: number | null; originLongitude: number | null;
  receiverPartyId: number | null; receiverName: string; receiverPhone: string | null; receiverNtn: string | null;
  destinationCity: string; destinationAddress: string | null; destinationLatitude: number | null; destinationLongitude: number | null;
  currentPlace: string; goods: string; packing: string; packageCount: number; weightKg: number; goodsValue: number | null;
  reason: string | null; freight: number; currencyCode: string; paymentTerm: FreightTerm;
  deliveredAt: string | null; receivedBy: string | null; receivedByPhone: string | null; deliveryNote: string | null;
  cancelledAt: string | null; cancelReason: string | null; canEdit: boolean;
  company: CargoCompany; events: BiltyEvent[]; movements: BiltyMovement[]; vehicle: BiltyVehicle | null;
}

export interface BiltyInput {
  senderId: number; receiverId: number; goods: string; packing: string; packageCount: number; weightKg: number;
  goodsValue: number | null; reason: string | null; freight: number; paymentTerm: FreightTerm;
}

export interface SavedBilty { id: number; biltyNo: string; isNew: boolean; }

export interface CargoVehicle {
  vehicleId: number; plate: string; name: string | null; vehicleType: string | null; payloadKg: number | null;
  /** Who usually drives it. */
  driverName: string | null; driverPhone: string | null;
  position: CargoPosition | null; busyLoadId: number | null; busyTo: string | null; busyExpectedAt: string | null; busySince: string | null; busyBilties: number;
  /** Where its last finished trip ended, and when. */
  lastTo: string | null; lastAt: string | null; inMaintenance: boolean;
}

export interface CargoDriver { name: string; phone: string | null; }

/** A vehicle of a company without GPS & Fleet. The API refuses it for the others: they have their own Vehicles page. */
export interface CargoVehicleInput { plate: string; vehicleType: string; payloadKg: number; driver: CargoDriver | null; }

export interface LoadBilty {
  id: number; biltyNo: string; packing: string; packageCount: number; weightKg: number;
  destinationCity: string; destinationAddress: string | null; destinationLatitude: number | null; destinationLongitude: number | null;
  receiverName: string; receiverPhone: string | null; freight: number; currencyCode: string; paymentTerm: FreightTerm;
  onBoard: boolean; kmLeft: number | null; expectedAt: string | null;
}

export interface CargoLoad {
  loadId: number; vehicleId: number; vehiclePlate: string; vehicleType: string | null; driverName: string | null; driverPhone: string | null;
  isOpen: boolean; fromPlace: string; loadedAt: string; leftAt: string | null; closedAt: string | null;
  position: CargoPosition | null; bilties: LoadBilty[]; packages: number; weightKg: number; company: CargoCompany | null;
}

export interface SavedLoad { id: number; isNew: boolean; }

/** `atVehicle`: the goods wait where the vehicle is; the API then takes the vehicle's own position. */
export interface UnloadInput { biltyIds: number[]; place: string; atVehicle: boolean; latitude: number | null; longitude: number | null; }
export interface DeliverInput { receivedBy: string; phone: string | null; note: string | null; }

export interface CargoTrackPoint { latitude: number; longitude: number; at: string; }
export interface CargoTrack { travelled: CargoTrackPoint[]; aheadPolyline: string | null; }

export const CARGO_PERMISSIONS = {
  view: 'Cargo.Consignments.View',
  manage: 'Cargo.Consignments.Manage',
  loads: 'Cargo.Loads.Manage',
} as const;

export const PACKINGS = ['cartons', 'bags', 'boxes', 'rolls', 'drums', 'crates', 'pallets'] as const;
export const OWN_VEHICLE_TYPES = ['Pickup', 'Shehzore', 'Mazda', 'Van', 'Truck', 'Trailer', 'Container truck', 'Other'] as const;
export const SEND_REASONS = ['Sale', 'Stock transfer', 'Return', 'Other'] as const;
/** The API's limit for one bilty (BiltyInputValidator.MaxPackages). */
export const MAX_PACKAGES = 5000;
/** The API's limit for what a vehicle carries (VehicleFieldRules.IsPayload). */
export const MAX_PAYLOAD = 200_000;
export const CANCEL_REASONS = ['The customer cancelled', 'The details are wrong', 'The goods are not ready'] as const;

export const TERMS: Record<FreightTerm, { label: string; hint: string }> = {
  ToPay: { label: 'To pay', hint: 'Receiver pays when the goods arrive' },
  Paid: { label: 'Paid', hint: 'Sender pays now' },
  OnAccount: { label: 'On account', hint: "Added to the sender's monthly account" },
};
export const TERM_ORDER: FreightTerm[] = ['ToPay', 'Paid', 'OnAccount'];

export const BILTY_STATUS: Record<BiltyStatus, { label: string; cls: string }> = {
  Waiting: { label: 'Waiting', cls: 'warn' },
  OnTheWay: { label: 'On the way', cls: 'ok' },
  Delivered: { label: 'Delivered', cls: 'info' },
  Cancelled: { label: 'Cancelled', cls: 'neutral' },
};
