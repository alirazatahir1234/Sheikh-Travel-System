class BookingListItem {
  const BookingListItem({
    required this.id,
    required this.bookingNumber,
    required this.customerId,
    required this.routeId,
    required this.pickupTime,
    required this.passengerCount,
    required this.totalAmount,
    required this.status,
    required this.createdAt,
    this.customerName,
    this.routeName,
    this.vehicleId,
    this.vehicleName,
    this.driverId,
    this.driverName,
    this.dropoffTime,
    this.notes,
  });

  final int id;
  final String bookingNumber;
  final int customerId;
  final String? customerName;
  final int routeId;
  final String? routeName;
  final int? vehicleId;
  final String? vehicleName;
  final int? driverId;
  final String? driverName;
  final DateTime pickupTime;
  final DateTime? dropoffTime;
  final int passengerCount;
  final double totalAmount;
  final String status;
  final String? notes;
  final DateTime createdAt;

  bool get needsDispatch =>
      status.toLowerCase() == 'pending' || status.toLowerCase() == 'confirmed';

  bool get isUnassigned => driverId == null || vehicleId == null;

  factory BookingListItem.fromJson(Map<String, dynamic> json) {
    return BookingListItem(
      id: json['id'] as int? ?? 0,
      bookingNumber: json['bookingNumber'] as String? ?? '',
      customerId: json['customerId'] as int? ?? 0,
      customerName: json['customerName'] as String?,
      routeId: json['routeId'] as int? ?? 0,
      routeName: json['routeName'] as String?,
      vehicleId: json['vehicleId'] as int?,
      vehicleName: json['vehicleName'] as String?,
      driverId: json['driverId'] as int?,
      driverName: json['driverName'] as String?,
      pickupTime: _date(json['pickupTime']) ??
          DateTime.fromMillisecondsSinceEpoch(0),
      dropoffTime: _date(json['dropoffTime']),
      passengerCount: json['passengerCount'] as int? ?? 0,
      totalAmount: (json['totalAmount'] as num? ?? 0)
              .toDouble(),
      status: '${json['status'] ?? ''}',
      notes: json['notes'] as String?,
      createdAt: _date(json['createdAt']) ??
          DateTime.fromMillisecondsSinceEpoch(0),
    );
  }
}

typedef BookingDetail = BookingListItem;

DateTime? _date(Object? raw) {
  if (raw == null) return null;
  if (raw is DateTime) return raw;
  return DateTime.tryParse(raw.toString());
}
