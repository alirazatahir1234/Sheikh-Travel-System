// ignore: unused_import
import 'package:intl/intl.dart' as intl;
import 'app_localizations.dart';

// ignore_for_file: type=lint

/// The translations for Urdu (`ur`).
class AppLocalizationsUr extends AppLocalizations {
  AppLocalizationsUr([String locale = 'ur']) : super(locale);

  @override
  String get appTitle => 'SheikhGo ٹریکنگ';

  @override
  String get pageNotFoundTitle => 'صفحہ نہیں ملا';

  @override
  String get pageNotFoundBody => 'یہ صفحہ موجود نہیں یا اب دستیاب نہیں ہے۔';

  @override
  String get goToDashboard => 'ڈیش بورڈ پر جائیں';

  @override
  String get owHome => 'ہوم';

  @override
  String get owMenu => 'مینو';

  @override
  String owSeeAll(String count) {
    return 'تمام $count دیکھیں';
  }

  @override
  String owNeedsYou(int count, String label) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$label کام آپ کے منتظر ہیں',
      one: '1 کام آپ کا منتظر ہے',
    );
    return '$_temp0';
  }

  @override
  String get owChooseCompany => 'کمپنی چنیں تاکہ ضروری کام نظر آئیں';

  @override
  String owCouldNotCheck(String what) {
    return 'چیک نہیں ہو سکا: $what';
  }

  @override
  String get owSourceSos => 'ایس او ایس';

  @override
  String get owSourceAlerts => 'الرٹس';

  @override
  String get owSourceSecurity => 'سیکیورٹی';

  @override
  String get owSourceVehicles => 'گاڑیاں';

  @override
  String get owSourceService => 'سروس';

  @override
  String get owSourcePapers => 'کاغذات';

  @override
  String get owAskAi => 'اے آئی سے پوچھیں';

  @override
  String get owMoving => 'چل رہی';

  @override
  String get owParked => 'کھڑی';

  @override
  String get owNoSignal => 'سگنل نہیں';

  @override
  String get owAll => 'تمام';

  @override
  String get owNoTracker => 'ٹریکر نہیں';

  @override
  String get owNeverSent => 'کبھی سگنل نہیں آیا';

  @override
  String get owJustNow => 'ابھی';

  @override
  String get owEngineOnStanding => 'انجن چالو، گاڑی کھڑی';

  @override
  String get owPressedSosState => 'ایس او ایس دبایا';

  @override
  String get owPlateOrDriver => 'پلیٹ یا ڈرائیور';

  @override
  String get owMap => 'نقشہ';

  @override
  String get owFindVehicle => 'گاڑی تلاش کریں';

  @override
  String get owNoVehicleHere => 'یہاں کوئی گاڑی نہیں۔';

  @override
  String get owNoDriver => 'ڈرائیور نہیں';

  @override
  String get owFilters => 'فلٹر';

  @override
  String get owOpen => 'کھولیں';

  @override
  String get owFollowLive => 'لائیو دیکھیں';

  @override
  String get owPastTrips => 'پچھلے سفر';

  @override
  String get owMoreDetails => 'مزید تفصیل';

  @override
  String get owDriver => 'ڈرائیور';

  @override
  String get owEngine => 'انجن';

  @override
  String get owOn => 'چالو';

  @override
  String get owOff => 'بند';

  @override
  String get owNotReported => 'معلوم نہیں';

  @override
  String owLastKnown(String value) {
    return '$value، آخری اطلاع';
  }

  @override
  String get owTrackerBattery => 'ٹریکر کی بیٹری';

  @override
  String get owNextService => 'اگلی سروس';

  @override
  String get owNotSet => 'درج نہیں';

  @override
  String get owPapers => 'کاغذات';

  @override
  String owPaperEnded(String name) {
    return '$name کی تاریخ ختم ہو گئی';
  }

  @override
  String get owPapersInDate => 'سب درست';

  @override
  String get owLockStopEngine => 'لاک، انجن بند';

  @override
  String get owToDo => 'باقی کام';

  @override
  String get owDone => 'مکمل';

  @override
  String get owSosButton => 'ایس او ایس کا بٹن دبا';

  @override
  String get owPowerCut => 'ٹریکر کی بجلی کٹ گئی';

  @override
  String get owTow => 'گاڑی کھینچی جا رہی ہے';

  @override
  String get owUrgentAlert => 'فوری الرٹ';

  @override
  String get owPossibleTheft => 'چوری کا خدشہ';

  @override
  String owNoSignalFor(String time) {
    return '$time سے سگنل نہیں';
  }

  @override
  String owVehiclesNoSignal(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count گاڑیوں کا سگنل نہیں',
      one: '1 گاڑی کا سگنل نہیں',
    );
    return '$_temp0';
  }

  @override
  String get owTooFastPlain => 'تیز رفتار';

  @override
  String get owHardBraking => 'سخت بریک';

  @override
  String get owHardAcceleration => 'تیزی سے رفتار بڑھائی';

  @override
  String get owLeftZonePlain => 'زون سے نکل گئی';

  @override
  String get owZoneAlert => 'زون کا الرٹ';

  @override
  String get owLowBattery => 'ٹریکر کی بیٹری کم ہے';

  @override
  String get owVehicleAlert => 'گاڑی کا الرٹ';

  @override
  String get owServiceLate => 'سروس میں دیر ہو گئی';

  @override
  String owServicesLate(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count سروسز میں دیر',
      one: '1 سروس میں دیر',
    );
    return '$_temp0';
  }

  @override
  String owPapersEnded(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count کاغذات کی تاریخ ختم',
      one: '1 کاغذ کی تاریخ ختم',
    );
    return '$_temp0';
  }

  @override
  String owPapersEndSoon(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count کاغذات جلد ختم',
      one: '1 کاغذ جلد ختم',
    );
    return '$_temp0';
  }

  @override
  String get owToday => 'آج';

  @override
  String owCallName(String name) {
    return '$name کو کال';
  }

  @override
  String get owCallDriver => 'ڈرائیور کو کال';

  @override
  String get owCall => 'کال';

  @override
  String get owSeeOnMap => 'نقشے پر دیکھیں';

  @override
  String get owSeeList => 'فہرست دیکھیں';

  @override
  String get owSeeService => 'سروس دیکھیں';

  @override
  String get owSeePapers => 'کاغذات دیکھیں';

  @override
  String get owSeeVehicle => 'گاڑی دیکھیں';

  @override
  String get owSeeTimes => 'اوقات دیکھیں';

  @override
  String get owOpenSecurity => 'سیکیورٹی کھولیں';

  @override
  String get owMarkedDone => 'مکمل ہو گیا';

  @override
  String get owCouldNotSave => 'محفوظ نہیں ہوا۔ دوبارہ کوشش کریں۔';

  @override
  String get owSosOverQuestion => 'کیا یہ ایس او ایس ختم ہو گیا؟';

  @override
  String get owSortedQuestion => 'کیا یہ مسئلہ حل ہو گیا؟';

  @override
  String get owMovesToDone => 'یہ آپ کی کمپنی میں سب کے لیے مکمل ہو جائے گا۔';

  @override
  String get owYesDone => 'جی، مکمل';

  @override
  String get owNotYet => 'ابھی نہیں';

  @override
  String get owNothingToDo => 'کوئی کام باقی نہیں';

  @override
  String get owNothingHereYet => 'ابھی یہاں کچھ نہیں';

  @override
  String get owClosesItself => 'سگنل آنے پر خود بند ہو جائے گا';

  @override
  String get owAllSosCalls => 'تمام ایس او ایس';

  @override
  String get owDrivingEvents => 'ڈرائیونگ کے واقعات';

  @override
  String owShowingOnly(String name) {
    return 'صرف $name';
  }

  @override
  String get owShowAll => 'سب دکھائیں';

  @override
  String get owOnTrip => 'سفر پر';

  @override
  String get owOnDuty => 'ڈیوٹی پر';

  @override
  String get owOffDuty => 'ڈیوٹی ختم';

  @override
  String get owOnLeave => 'چھٹی پر';

  @override
  String get owSuspended => 'معطل';

  @override
  String get owNotActive => 'فعال نہیں';

  @override
  String get owNoVehicle => 'گاڑی نہیں';

  @override
  String get owAdd => 'شامل کریں';

  @override
  String get owNameOrPlate => 'نام یا پلیٹ';

  @override
  String get owLicenceEnded => 'لائسنس کی تاریخ ختم';

  @override
  String get owLicenceEndsSoon => 'لائسنس جلد ختم';

  @override
  String owSuspendedHasVehicle(String plate) {
    return 'معطل ہے، مگر $plate اس کے پاس ہے';
  }

  @override
  String get owNotVerified => 'ابھی تصدیق نہیں ہوئی';

  @override
  String get owNoDriversYet => 'ابھی کوئی ڈرائیور نہیں';

  @override
  String get owNoDriverHere => 'یہاں کوئی ڈرائیور نہیں۔';

  @override
  String get owSosCheckFailed => 'ایس او ایس چیک نہیں ہو سکا';

  @override
  String get owSafetyScore => 'سیفٹی اسکور';

  @override
  String get owNoPhone => 'فون نمبر نہیں';

  @override
  String get owCouldNotCall => 'فون ایپ نہیں کھلی';

  @override
  String get owWork => 'کام';

  @override
  String get owMoneyPapers => 'پیسے اور کاغذات';

  @override
  String get owYou => 'آپ';

  @override
  String get owTripsBookings => 'سفر اور بکنگ';

  @override
  String get owWhoDrivesWhat => 'کون سی گاڑی کس کے پاس';

  @override
  String get owServiceRepair => 'سروس اور مرمت';

  @override
  String get owZonesParking => 'زون اور پارکنگ';

  @override
  String get owLockTheft => 'لاک اور چوری';

  @override
  String get owFuel => 'ایندھن';

  @override
  String get owEarningsPay => 'کمائی اور ڈرائیور کی ادائیگی';

  @override
  String get owReports => 'رپورٹس';

  @override
  String get owNotifications => 'اطلاعات';

  @override
  String get owProfileSettings => 'پروفائل اور سیٹنگز';

  @override
  String get owHelp => 'مدد';

  @override
  String get owRecentActivity => 'حالیہ سرگرمی';

  @override
  String get owCouldNotLoad => 'لوڈ نہیں ہو سکا';

  @override
  String get owTryAgain => 'دوبارہ کوشش کریں';

  @override
  String get owBack => 'واپس';

  @override
  String get owClear => 'صاف کریں';

  @override
  String get owClose => 'بند کریں';

  @override
  String owToDoCount(String count) {
    return '$count باقی';
  }

  @override
  String get owVehicleGone => 'یہ گاڑی آپ کی فہرست میں نہیں';

  @override
  String get owDueToday => 'آج ہونی ہے';

  @override
  String get owTamper => 'ٹریکر سے چھیڑ چھاڑ ہوئی';

  @override
  String get owNotArrived => 'وقت پر نہیں پہنچی';

  @override
  String get owStayedTooLong => 'بہت دیر رکی رہی';

  @override
  String get owEngineOnInZone => 'کھڑی گاڑی کا انجن چالو';

  @override
  String owMovingAgo(String time) {
    return 'چل رہی تھی، $time';
  }

  @override
  String get owVehicleName => 'گاڑی';

  @override
  String get owFollowNeedsTracker =>
      'لائیو دیکھنے کے لیے اس گاڑی میں ٹریکر ہونا ضروری ہے';

  @override
  String get owFollowNeedsSignal =>
      'ٹریکر کا سگنل آتے ہی آپ اسے لائیو دیکھ سکیں گے';

  @override
  String get owNotAllChecked => 'سب کچھ چیک نہیں ہو سکا';

  @override
  String get owPickCompany => 'کمپنی چنیں';

  @override
  String get owAllCompanies => 'تمام کمپنیاں';

  @override
  String get owVehiclesNotLoaded => 'گاڑیاں لوڈ نہیں ہو سکیں';

  @override
  String get owNoVehiclesYet => 'ابھی کوئی گاڑی نہیں';

  @override
  String get owMapOfVehicles => 'آپ کی گاڑیوں کا نقشہ';

  @override
  String get owSearchAll => 'گاڑی، ڈرائیور یا سفر تلاش کریں';

  @override
  String get owBookings => 'بکنگ';

  @override
  String get owZones => 'زون';

  @override
  String get owParking => 'پارکنگ';

  @override
  String get owTheftProtection => 'چوری سے حفاظت';

  @override
  String get owAlertsByKind => 'قسم کے حساب سے الرٹس';

  @override
  String get owEarnings => 'کمائی';

  @override
  String get owDriverPay => 'ڈرائیور کی ادائیگی';

  @override
  String get owAllReports => 'تمام رپورٹس';

  @override
  String get owKmDriven => 'کتنے کلومیٹر چلی';

  @override
  String get owProfile => 'پروفائل';

  @override
  String get owSettings => 'سیٹنگز';

  @override
  String get owSettingsSub => 'زبان، ڈارک موڈ، سائن آؤٹ';

  @override
  String get owAlerts => 'الرٹس';

  @override
  String get owMoreAlerts => 'ان کے علاوہ بھی الرٹس ہیں';

  @override
  String get owChoose => 'چنیں';

  @override
  String get owShowingSome => 'صرف کچھ الرٹس نظر آ رہے ہیں';

  @override
  String get owTypeTow => 'گاڑی کھینچنے کے الرٹس';

  @override
  String get owTypePowerCut => 'بجلی کٹنے کے الرٹس';

  @override
  String get owTypeLowBattery => 'کم بیٹری کے الرٹس';

  @override
  String get owAlsoToday => 'آج یہ بھی ہوا';

  @override
  String get owLicenceEndedOrSoon => 'لائسنس ختم یا جلد ختم ہونے والا';

  @override
  String get owChooseCompanyDrivers => 'ڈرائیورز دیکھنے کے لیے کمپنی چنیں';

  @override
  String get owChooseCompanyButton => 'کمپنی چنیں';

  @override
  String get owVehicles => 'گاڑیاں';

  @override
  String get owTrackerSignal => 'ٹریکر کا سگنل';

  @override
  String get owGood => 'اچھا';

  @override
  String get owWeak => 'کمزور';

  @override
  String get owHasDriver => 'ڈرائیور ہے';

  @override
  String get owHasAlert => 'الرٹ ہے';

  @override
  String get owNoAlert => 'الرٹ نہیں';

  @override
  String get owNotOnMap => 'نقشے پر نہیں، جگہ معلوم نہیں';

  @override
  String owMoreTypePlate(int count) {
    return '$count اور ہیں۔ پلیٹ یا ڈرائیور لکھیں۔';
  }

  @override
  String get owSearch => 'تلاش';

  @override
  String owSecondsAgo(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count سیکنڈ پہلے',
      one: '1 سیکنڈ پہلے',
    );
    return '$_temp0';
  }

  @override
  String owMinutesAgo(int count) {
    return '$count منٹ پہلے';
  }

  @override
  String owHoursAgo(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count گھنٹے پہلے',
      one: '1 گھنٹہ پہلے',
    );
    return '$_temp0';
  }

  @override
  String owDaysAgo(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count دن پہلے',
      one: '1 دن پہلے',
    );
    return '$_temp0';
  }

  @override
  String owSpanMinutes(int count) {
    return '$count منٹ';
  }

  @override
  String owSpanHours(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count گھنٹے',
      one: '1 گھنٹہ',
    );
    return '$_temp0';
  }

  @override
  String owSpanDays(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count دن',
      one: '1 دن',
    );
    return '$_temp0';
  }

  @override
  String owSpeed(String speed) {
    return '$speed کلومیٹر فی گھنٹہ';
  }

  @override
  String owInKm(String km) {
    return '$km کلومیٹر بعد';
  }

  @override
  String owLateByKm(String km) {
    return '$km کلومیٹر دیر';
  }

  @override
  String owInDays(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count دن میں',
      one: '1 دن میں',
    );
    return '$_temp0';
  }

  @override
  String owDaysLate(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count دن دیر',
      one: '1 دن دیر',
    );
    return '$_temp0';
  }

  @override
  String owTooFast(String speed) {
    return 'تیز رفتار: $speed کلومیٹر';
  }

  @override
  String owLimit(String speed) {
    return 'حد $speed';
  }

  @override
  String owTitleTimes(int count, String title) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$title، $count بار',
      one: '$title',
    );
    return '$_temp0';
  }

  @override
  String owPaperEndsIn(int count, String name) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$name $count دن میں ختم',
      one: '$name 1 دن میں ختم',
      zero: '$name آج ختم',
    );
    return '$_temp0';
  }

  @override
  String owEngineTimes(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: 'انجن $count بار چالو اور بند',
      one: 'انجن 1 بار چالو یا بند',
    );
    return '$_temp0';
  }

  @override
  String get owNeverReported => 'ٹریکر نہیں، یا ابھی تک کچھ نہیں بھیجا';

  @override
  String get owAllWell => 'ابھی آپ کے لیے کوئی کام نہیں';

  @override
  String get owTypeTrackerAlarm => 'ٹریکر کا الارم';

  @override
  String get owTypeFuel => 'شاید تیل نکالا گیا';

  @override
  String get owTypeEngineFault => 'انجن میں خرابی';

  @override
  String get owTypeIdling => 'انجن چالو، گاڑی دیر سے کھڑی';

  @override
  String get owTypeService => 'سروس کا وقت ہو گیا';

  @override
  String get owUndo => 'واپس لیں';

  @override
  String owNoSignalSince(String time) {
    return '$time سے سگنل نہیں';
  }

  @override
  String get owList => 'فہرست';

  @override
  String owLeftZone(String zone) {
    return '$zone سے نکل گئی';
  }

  @override
  String owPressedSos(String name) {
    return '$name نے ایس او ایس دبایا';
  }

  @override
  String owLastSeenAt(String place) {
    return 'آخری بار $place پر';
  }

  @override
  String get statusStarted => 'شروع ہو گیا';

  @override
  String get statusCancelled => 'منسوخ';

  @override
  String get statusEnRoute => 'راستے میں';

  @override
  String get statusPendingApproval => 'منظوری کی منتظر';

  @override
  String get statusRejected => 'مسترد';

  @override
  String get statusConverted => 'تبدیل شدہ';

  @override
  String get statusDraft => 'مسودہ';

  @override
  String get statusInProgress => 'جاری';

  @override
  String get statusWaitingForParts => 'پرزوں کا انتظار';

  @override
  String get statusClosed => 'بند';

  @override
  String get statusCorrective => 'اصلاحی';

  @override
  String get statusPreventive => 'احتیاطی';

  @override
  String get statusLow => 'کم';

  @override
  String get statusMedium => 'درمیانی';

  @override
  String get statusHigh => 'زیادہ';

  @override
  String get statusTransmission => 'گیئر باکس';

  @override
  String get statusBrake => 'بریک';

  @override
  String get statusTire => 'ٹائر';

  @override
  String get statusElectrical => 'بجلی کا نظام';

  @override
  String get statusAc => 'اے سی';

  @override
  String get statusBodyDamage => 'باڈی کا نقصان';

  @override
  String get statusOilChange => 'آئل تبدیلی';

  @override
  String get statusOther => 'دیگر';

  @override
  String get statusPetrol => 'پیٹرول';

  @override
  String get statusDiesel => 'ڈیزل';

  @override
  String get statusCng => 'سی این جی';

  @override
  String get statusGeneral => 'عام';

  @override
  String get statusDepot => 'ڈپو';

  @override
  String get statusCustomerSite => 'کسٹمر کی جگہ';

  @override
  String get statusAccepted => 'قبول شدہ';

  @override
  String get statusArrived => 'پہنچ گیا';

  @override
  String get statusOnboard => 'سوار';

  @override
  String get ownerTracking => 'مالک کی ٹریکنگ';

  @override
  String get fleetOperations => 'فلیٹ آپریشنز';

  @override
  String get sessionExpired2 => 'سیشن ختم ہو گیا';

  @override
  String get accessRestricted => 'رسائی محدود';

  @override
  String get workOrders => 'ورک آرڈرز';

  @override
  String get user => 'صارف';

  @override
  String get allShapes => 'تمام شکلیں';

  @override
  String get anyStatus => 'کوئی بھی اسٹیٹس';

  @override
  String get noVehiclesFound2 => 'کوئی گاڑی نہیں ملی';

  @override
  String get accessRestricted2 => 'رسائی محدود';

  @override
  String get liveTracking => 'لائیو ٹریکنگ';

  @override
  String get open => 'کھلی';

  @override
  String get event => 'واقعہ';

  @override
  String get area => 'علاقہ';

  @override
  String get heading => 'سمت';

  @override
  String get resolving => 'معلوم کیا جا رہا ہے…';

  @override
  String get pleaseTryAgain => 'براہ کرم دوبارہ کوشش کریں۔';

  @override
  String get critical2 => 'اہم';

  @override
  String get warning2 => 'انتباہ';

  @override
  String get info2 => 'معلومات';

  @override
  String get upcoming => 'آنے والی';

  @override
  String get inProgress => 'جاری';

  @override
  String get wos => 'ورک آرڈرز';

  @override
  String get expiredDocs => 'ختم شدہ دستاویزات';

  @override
  String get due7d => '7 دن میں واجب';

  @override
  String get goodMorning => 'صبح بخیر';

  @override
  String get goodAfternoon => 'سہ پہر بخیر';

  @override
  String get goodEvening => 'شام بخیر';

  @override
  String get vehicle2 => 'گاڑی: ';

  @override
  String get tow => 'کھینچی گئی';

  @override
  String get powerCut => 'بجلی منقطع';

  @override
  String get lowBattery => 'کم بیٹری';

  @override
  String get consumed => 'استعمال شدہ';

  @override
  String get dashboard => 'ڈیش بورڈ';

  @override
  String get stopDuration => 'رکنے کا دورانیہ';

  @override
  String get accuracy => 'درستگی';

  @override
  String get geofence2 => 'جیو فینس';

  @override
  String get parked => 'کھڑی';

  @override
  String get good => 'اچھا';

  @override
  String get weak => 'کمزور';

  @override
  String get withAlerts => 'الرٹس والی';

  @override
  String get noAlerts2 => 'بغیر الرٹس';

  @override
  String get last6h => 'پچھلے 6 گھنٹے';

  @override
  String get custom => 'اپنی مرضی';

  @override
  String get monitoringPrototype => 'نگرانی جاری (پروٹوٹائپ)';

  @override
  String cameraUnavailable(Object p0) {
    return 'کیمرہ دستیاب نہیں: $p0';
  }

  @override
  String get licenseExpired => 'لائسنس ختم';

  @override
  String get licenseExpiring => 'لائسنس ختم ہونے والا';

  @override
  String get searchNameOrPhone => 'نام یا فون تلاش کریں…';

  @override
  String get searchNamePlateOrDriver => 'نام، نمبر پلیٹ یا ڈرائیور تلاش کریں…';

  @override
  String driver4(Object p0) {
    return 'ڈرائیور #$p0';
  }

  @override
  String get newCheck => 'نیا معائنہ';

  @override
  String company3(Object p0) {
    return 'کمپنی #$p0';
  }

  @override
  String get needsAttention => 'توجہ طلب';

  @override
  String get activeNow => 'اس وقت فعال';

  @override
  String get mfaRequired => 'MFA ضروری ہے';

  @override
  String get passwordExpired => 'پاس ورڈ ختم ہو گیا';

  @override
  String get assignedVehicle => 'سونپی گئی گاڑی';

  @override
  String get weekly => 'ہفتہ وار';

  @override
  String get monthly => 'ماہانہ';

  @override
  String get yearly => 'سالانہ';

  @override
  String get rectangle => 'مستطیل';

  @override
  String get outsideStale => 'باہر · پرانی لوکیشن';

  @override
  String get cost => 'خرچ';

  @override
  String get refills => 'ری فِل';

  @override
  String get efficiency2 => 'کارکردگی';

  @override
  String get lastSeen2 => 'آخری بار دیکھا گیا';

  @override
  String get battery => 'بیٹری';

  @override
  String get gsmSignal => 'GSM سگنل';

  @override
  String get odometer => 'اوڈومیٹر';

  @override
  String get serviceSchedule => 'سروس شیڈول';

  @override
  String get fromDate => 'شروع کی تاریخ';

  @override
  String get fromTime => 'شروع کا وقت';

  @override
  String get toDate => 'آخری تاریخ';

  @override
  String get toTime => 'آخری وقت';

  @override
  String get avgSpeed => 'اوسط رفتار';

  @override
  String get maxSpeed => 'زیادہ سے زیادہ رفتار';

  @override
  String get engine => 'انجن';

  @override
  String get overspeed => 'تیز رفتاری';

  @override
  String get harshBrake => 'اچانک بریک';

  @override
  String get harshAccel => 'اچانک رفتار';

  @override
  String get end => 'اختتام';

  @override
  String get from2 => 'از';

  @override
  String get to2 => 'تا';

  @override
  String get time => 'وقت';

  @override
  String get currentSpeed => 'موجودہ رفتار';

  @override
  String get playRate => 'چلانے کی رفتار';

  @override
  String maxKmH2(Object p0) {
    return 'زیادہ سے زیادہ $p0 کلومیٹر فی گھنٹہ';
  }

  @override
  String get addressUnavailable => 'پتہ دستیاب نہیں';

  @override
  String get navigateStillWorksFromAddress => 'پتے سے راستہ پھر بھی ملتا ہے۔';

  @override
  String get moreThan99UnreadNotifications => '99 سے زیادہ غیر پڑھے نوٹیفکیشنز';

  @override
  String get couldNotCompleteRequestPleaseCheck =>
      'درخواست مکمل نہیں ہو سکی۔ کنکشن چیک کر کے دوبارہ کوشش کریں۔';

  @override
  String get granted => 'اجازت ہے';

  @override
  String get denied => 'اجازت نہیں';

  @override
  String get blocked => 'بند';

  @override
  String get restricted => 'محدود';

  @override
  String get limited => 'جزوی';

  @override
  String get company2 => 'کمپنی';

  @override
  String get whyIsMyLocationShared => 'میری لوکیشن کیوں شیئر ہوتی ہے؟';

  @override
  String get gpsPointsAreSharedWithYour =>
      'ڈیوٹی یا فعال ٹرپ کے دوران GPS پوائنٹس آپریشنز اور حفاظت کے لیے آپ کی تنظیم کے ساتھ شیئر ہوتے ہیں۔ ٹریکنگ اسٹیٹس سیٹنگز میں لوکیشن اور GPS کے تحت دیکھ سکتے ہیں۔';

  @override
  String get whatHappensWhenIAmOffline => 'آف لائن ہونے پر کیا ہوتا ہے؟';

  @override
  String get attendanceFuelTripsInspectionsAndDocuments =>
      'حاضری، فیول، ٹرپس، معائنے اور دستاویزات آف لائن قطار میں رکھے جا سکتے ہیں اور کنکشن ملنے پر سنک ہو جاتے ہیں۔ ناکام آئٹمز آف لائن سنک میں دوبارہ کوشش کے اختیار کے ساتھ نظر آتے ہیں۔';

  @override
  String get howDoITurnNotificationsOn => 'نوٹیفکیشنز کیسے آن یا بند کروں؟';

  @override
  String get useQuickSettingsNotificationsOrAlerts =>
      'سیٹنگز اسکرین پر فوری سیٹنگز ← نوٹیفکیشنز (یا الرٹس) استعمال کریں۔ ڈیوائس پر سسٹم کی اجازت بھی درکار ہو سکتی ہے۔';

  @override
  String get whoDoIContactForAccount =>
      'اکاؤنٹ تک رسائی کے لیے کس سے رابطہ کروں؟';

  @override
  String get contactYourFleetAdministratorForCredentials =>
      'لاگ ان معلومات، درستگی یا رسائی کی درخواست کے لیے اپنے فلیٹ ایڈمنسٹریٹر سے رابطہ کریں۔ ای میل سیٹ ہو تو ایپ کے مسائل کے لیے سپورٹ سے رابطہ کریں۔';

  @override
  String get initializing => 'شروع ہو رہا ہے…';

  @override
  String get cameraPrototypeRunsOnIosAndroid =>
      'کیمرہ پروٹوٹائپ iOS/Android بلڈز پر چلتا ہے۔';

  @override
  String get couldnTLoadAlerts => 'الرٹس لوڈ نہیں ہو سکے';

  @override
  String get weCouldnTFetchLatestAlerts =>
      'تازہ ترین الرٹس نہیں مل سکے۔ انٹرنیٹ کنکشن چیک کر کے دوبارہ کوشش کریں۔';

  @override
  String get syncedJustNow => 'ابھی سنک ہوا';

  @override
  String completedInProgress(Object p0, Object p1) {
    return '$p0 مکمل · $p1 جاری';
  }

  @override
  String get noFuelLoggedToday => 'آج کوئی فیول درج نہیں';

  @override
  String dueOverdue(Object p0, Object p1) {
    return '$p0 واجب · $p1 تاخیر شدہ';
  }

  @override
  String get noVehicleAssigned => 'کوئی گاڑی سونپی نہیں گئی';

  @override
  String get manageVehicles => 'گاڑیاں سنبھالیں';

  @override
  String get allTrips => 'تمام ٹرپس';

  @override
  String get allDrivers => 'تمام ڈرائیورز';

  @override
  String get fuelLogs => 'فیول ریکارڈ';

  @override
  String get maint => 'مینٹیننس';

  @override
  String get readyToAssign => 'سونپنے کے لیے تیار';

  @override
  String get viewAll4 => 'سب دیکھیں ←';

  @override
  String passwordExpiresInD(Object p0) {
    return 'پاس ورڈ $p0 دن میں ختم ہو گا';
  }

  @override
  String get whatIsMyFleetStatus => 'میرے فلیٹ کی کیا صورتحال ہے؟';

  @override
  String get estimatedSettlementsAllocatedByTripGross =>
      'اندازاً (سیٹلمنٹس ٹرپ کی کل آمدنی کے حساب سے)';

  @override
  String circleMRadius(Object p0) {
    return 'دائرہ · $p0 میٹر رداس';
  }

  @override
  String get noVehicleStateYetAppearsAfter =>
      'ابھی گاڑی کی حالت معلوم نہیں — اگلی لوکیشن کے بعد نظر آئے گی۔';

  @override
  String get notAssignedToAnyVehicleBranch =>
      'کسی گاڑی، برانچ یا شعبے کو سونپا نہیں گیا۔';

  @override
  String get noEnterExitEventsInLast =>
      'پچھلے 7 دنوں میں داخل/نکلنے کا کوئی واقعہ نہیں۔';

  @override
  String get tapMapToPlaceCentre => 'مرکز رکھنے کے لیے نقشے پر ٹیپ کریں۔';

  @override
  String get dragPinToMoveSliderSets =>
      'پن کو کھینچ کر ہٹائیں · سلائیڈر سے رداس بدلیں۔';

  @override
  String tapToAddPoints3Minimum(Object p0) {
    return 'پوائنٹس شامل کرنے کے لیے ٹیپ کریں ($p0/3 کم از کم)۔';
  }

  @override
  String shapeClosedPointsDragPointsTo(Object p0) {
    return 'شکل مکمل · $p0 پوائنٹس۔ بدلنے کے لیے پوائنٹس کھینچیں۔';
  }

  @override
  String get tapOppositeCorner => 'مخالف کونے پر ٹیپ کریں۔';

  @override
  String get tapOneCornerThenOppositeCorner =>
      'ایک کونے پر ٹیپ کریں، پھر مخالف کونے پر۔';

  @override
  String get dragCornerToResize => 'سائز بدلنے کے لیے کونا کھینچیں۔';

  @override
  String get showAllVehiclesOfflineMoreThan =>
      '15 منٹ سے زیادہ آف لائن تمام گاڑیاں دکھائیں';

  @override
  String get showOverspeedVehiclesRightNow => 'اس وقت تیز رفتار گاڑیاں دکھائیں';

  @override
  String get summarizeTodaySGpsAlerts => 'آج کے GPS الرٹس کا خلاصہ دیں';

  @override
  String get whichVehiclesHaveLowBattery => 'کن گاڑیوں کی بیٹری کم ہے؟';

  @override
  String get listGeofenceViolationsToday =>
      'آج کی جیو فینس خلاف ورزیوں کی فہرست';

  @override
  String circleM(Object p0) {
    return 'دائرہ · $p0 میٹر';
  }

  @override
  String get imeiUniqueId => 'IMEI / منفرد ID';

  @override
  String get expiryDateOptional => 'میعاد ختم ہونے کی تاریخ (اختیاری)';

  @override
  String get tryClearingSearchOrFilters => 'تلاش یا فلٹرز صاف کر کے دیکھیں۔';

  @override
  String get n0VehiclesVehiclesForThisTenant =>
      '0 گاڑیاں — اس کمپنی کی گاڑیاں شامل ہونے پر یہاں نظر آئیں گی۔';

  @override
  String get sessionExpiredPleaseSignInAgain2 =>
      'سیشن ختم ہو گیا — براہ کرم دوبارہ سائن ان کریں۔';

  @override
  String get accessRestrictedYourAccountRoleOr =>
      'رسائی محدود — آپ کے اکاؤنٹ کے رول یا کمپنی کے پلان میں یہ اجازت شامل نہیں۔ اگر اجازتیں حال ہی میں بدلی ہیں تو سائن آؤٹ کر کے دوبارہ سائن ان کریں۔';

  @override
  String get couldNotLoadVehicles => 'گاڑیاں لوڈ نہیں ہو سکیں';

  @override
  String get noLiveVehicles => 'کوئی لائیو گاڑی نہیں';

  @override
  String get noVehiclesCurrentlyReporting =>
      'اس وقت کوئی گاڑی رپورٹ نہیں کر رہی';

  @override
  String get fleetDataNotLoadedYet => 'فلیٹ ڈیٹا ابھی لوڈ نہیں ہوا';

  @override
  String fleetDataUpdated(Object p0) {
    return 'فلیٹ ڈیٹا اپ ڈیٹ $p0';
  }

  @override
  String get vehicleCannotBeAssigned => 'گاڑی سونپی نہیں جا سکتی۔';

  @override
  String get avgMax => 'اوسط / زیادہ سے زیادہ';

  @override
  String get distanceSoFar => 'اب تک کا فاصلہ';

  @override
  String get unknown => 'نامعلوم';

  @override
  String get positionAvailable => 'لوکیشن دستیاب';

  @override
  String sosCouldNotReachServerCall(Object p0) {
    return 'SOS سرور تک نہیں پہنچ سکا: $p0 نیچے سے براہ راست مدد کے لیے کال کریں۔';
  }

  @override
  String get thisTripHasNoPickupOr =>
      'اس ٹرپ کے پک اپ یا ڈراپ آف کوآرڈینیٹس نہیں ہیں۔';

  @override
  String get somethingWentWrong => 'کچھ غلط ہو گیا';

  @override
  String get search => 'تلاش…';

  @override
  String get noActiveFleetAlertsAtMoment =>
      'اس وقت فلیٹ کا کوئی فعال الرٹ نہیں۔';

  @override
  String get resolvedFleetAlertsWillAppearHere =>
      'حل شدہ فلیٹ الرٹس یہاں نظر آئیں گے۔';

  @override
  String thereAreNoActiveAlertsFor(Object p0) {
    return 'اس وقت آپ کے فلیٹ کا کوئی فعال $p0 الرٹ نہیں۔';
  }

  @override
  String get thereAreNoAlertsMatchingYour =>
      'منتخب فلٹرز سے کوئی الرٹ نہیں ملا۔';

  @override
  String get resolutionNotes2 => 'حل کے نوٹس…';

  @override
  String get tripInfo => 'ٹرپ کی معلومات';

  @override
  String route2(Object p0) {
    return 'روٹ #$p0';
  }

  @override
  String get passengers => 'مسافر';

  @override
  String get amount => 'رقم';

  @override
  String get dispatch => 'ڈسپیچ';

  @override
  String get unassigned => 'کسی کو نہیں سونپا';

  @override
  String get queue => 'قطار';

  @override
  String get confirmed => 'تصدیق شدہ';

  @override
  String get selectVehicleForThisDriver => 'اس ڈرائیور کے لیے گاڑی چنیں';

  @override
  String get selectVehicleForThisBooking => 'اس بکنگ کے لیے گاڑی چنیں';

  @override
  String get selectVehicleForThisTrip => 'اس ٹرپ کے لیے گاڑی چنیں';

  @override
  String get selectDriver => 'ڈرائیور چنیں';

  @override
  String get selectDriverForThisBooking => 'اس بکنگ کے لیے ڈرائیور چنیں';

  @override
  String get selectDriverForThisTrip => 'اس ٹرپ کے لیے ڈرائیور چنیں';

  @override
  String get selectDriverForThisVehicle => 'اس گاڑی کے لیے ڈرائیور چنیں';

  @override
  String serverUnavailableCheckYourConnection(Object p0) {
    return 'سرور دستیاب نہیں — کنکشن چیک کریں۔ ($p0)';
  }

  @override
  String couldNotLoadPullToRefresh(Object p0, Object p1) {
    return '$p0 لوڈ نہیں ہو سکا: $p1۔ ریفریش کے لیے نیچے کھینچیں۔';
  }

  @override
  String someSectionsCouldNotLoadPull(Object p0) {
    return 'کچھ حصے لوڈ نہیں ہو سکے: $p0۔ ریفریش کے لیے نیچے کھینچیں۔';
  }

  @override
  String get todayAtGlance => 'آج ایک نظر میں';

  @override
  String get liveFleet => 'لائیو فلیٹ';

  @override
  String get vehiclesNeedingAttention => 'توجہ طلب گاڑیاں';

  @override
  String get neverSeen => 'کبھی رابطہ نہیں ہوا';

  @override
  String get fleetHealth => 'فلیٹ کی صحت';

  @override
  String get todaySKpis => 'آج کے KPIs';

  @override
  String get myVehicle => 'میری گاڑی';

  @override
  String get pendingAssignments => 'زیر التوا اسائنمنٹس';

  @override
  String get documentsLicenses => 'دستاویزات اور لائسنس';

  @override
  String get trackInRealTime => 'لائیو ٹریک کریں';

  @override
  String get viewAllAlerts => 'تمام الرٹس دیکھیں';

  @override
  String get analyticsInsights => 'تجزیہ اور بصیرت';

  @override
  String get quickActions => 'فوری کام';

  @override
  String get licenseCompliance => 'لائسنس اور تعمیل';

  @override
  String get license => 'لائسنس';

  @override
  String get expiry => 'میعاد';

  @override
  String get licenseStatus => 'لائسنس اسٹیٹس';

  @override
  String get expiringSoon => 'جلد ختم ہونے والا';

  @override
  String get valid => 'درست';

  @override
  String get verification => 'تصدیق';

  @override
  String get assignment => 'اسائنمنٹ';

  @override
  String get plate => 'نمبر پلیٹ';

  @override
  String get branch2 => 'برانچ';

  @override
  String get availability => 'دستیابی';

  @override
  String get rating => 'ریٹنگ';

  @override
  String get assignmentHistory => 'اسائنمنٹ ہسٹری';

  @override
  String get performance => 'کارکردگی';

  @override
  String get violations => 'خلاف ورزیاں';

  @override
  String get attendance30Days => 'حاضری (30 دن)';

  @override
  String get hireDate => 'ملازمت کی تاریخ';

  @override
  String get experience => 'تجربہ';

  @override
  String get completion => 'تکمیل';

  @override
  String get revenue => 'آمدنی';

  @override
  String get presentDays => 'حاضر دن';

  @override
  String get assigned => 'سونپا گیا';

  @override
  String realtimeLastUpdate(Object p0, Object p1) {
    return 'لائیو: $p0 · آخری اپ ڈیٹ $p1';
  }

  @override
  String get youDoNotHavePermissionTo3 =>
      'آپ کو GPS ٹرپ ہسٹری دیکھنے کی اجازت نہیں۔';

  @override
  String get thisPeriodIsTakingLongerThan =>
      'یہ مدت معمول سے زیادہ دیر میں لوڈ ہو رہی ہے۔ دوبارہ کوشش کریں یا کم مدت چنیں۔';

  @override
  String get speed => 'رفتار';

  @override
  String get lastGpsUpdate => 'آخری GPS اپ ڈیٹ';

  @override
  String get noGpsData => 'کوئی GPS ڈیٹا نہیں';

  @override
  String get vehiclesInThisZone => 'اس زون میں گاڑیاں';

  @override
  String get recentEvents7Days => 'حالیہ واقعات (7 دن)';

  @override
  String notInsideAnyZone(Object p0) {
    return 'کسی زون کے اندر نہیں · $p0';
  }

  @override
  String notInsideAnyZoneNearestCircle(Object p0, Object p1, Object p2) {
    return 'کسی زون کے اندر نہیں · قریب ترین دائرہ $p0 ($p1 میٹر) · $p2';
  }

  @override
  String get whyIsThisRequestRejected => 'یہ درخواست کیوں مسترد کی جا رہی ہے؟';

  @override
  String get requestRejected => 'درخواست مسترد ہو گئی';

  @override
  String get convertedToWorkOrder => 'ورک آرڈر میں بدل دی گئی';

  @override
  String get type => 'قسم';

  @override
  String get date => 'تاریخ';

  @override
  String get location => 'جگہ';

  @override
  String get driverNotes => 'ڈرائیور کے نوٹس';

  @override
  String get approved => 'منظور شدہ';

  @override
  String get rejection => 'مسترد';

  @override
  String get rejectedBy => 'مسترد کرنے والا';

  @override
  String get requestApproved => 'درخواست منظور ہو گئی';

  @override
  String get workshop => 'ورکشاپ';

  @override
  String get technician => 'ٹیکنیشن';

  @override
  String get labor => 'مزدوری';

  @override
  String get parts => 'پرزے';

  @override
  String get totalCost2 => 'کل خرچ';

  @override
  String get created => 'بنایا گیا';

  @override
  String get start => 'شروع';

  @override
  String get techNotes => 'ٹیکنیشن کے نوٹس';

  @override
  String get describeIssueMin10Chars => 'مسئلہ بیان کریں (کم از کم 10 حروف)';

  @override
  String get eGOilChange => 'مثلاً آئل تبدیلی';

  @override
  String get due => 'واجب';

  @override
  String get lastService => 'آخری سروس';

  @override
  String get noUpcomingMaintenance =>
      'آپ کی گاڑی کے لیے کوئی آنے والی مینٹیننس نہیں ہے۔';

  @override
  String get inShop => 'ورکشاپ میں';

  @override
  String get overdue => 'تاخیر شدہ';

  @override
  String get activeWo => 'فعال ورک آرڈر';

  @override
  String get destination => 'منزل';

  @override
  String get openAlerts => 'کھلے الرٹس';

  @override
  String get scheduled => 'طے شدہ';

  @override
  String get live => 'لائیو';

  @override
  String ofLabel(Object p0, Object p1) {
    return '#$p0 از $p1';
  }

  @override
  String get topPerformerYouQualifyForFleet =>
      'بہترین کارکردگی — آپ اس مدت کے فلیٹ انعامات کے اہل ہیں۔';

  @override
  String get coachingRecommendedReviewSafetyAndOn =>
      'رہنمائی تجویز ہے — ڈسپیچ کے ساتھ حفاظت اور وقت کی پابندی کے اہداف دیکھیں۔';

  @override
  String get someTelematicsInputsWereUnavailableScore =>
      'کچھ ٹیلی میٹکس ڈیٹا دستیاب نہیں تھا؛ اسکور صرف ٹرپس اور الرٹس سے بنا ہے۔';

  @override
  String get fullName => 'پورا نام';

  @override
  String get email2 => 'ای میل';

  @override
  String get organization2 => 'تنظیم';

  @override
  String get organizationRole2 => 'تنظیم میں رول';

  @override
  String get department => 'شعبہ';

  @override
  String get jobTitle => 'عہدہ';

  @override
  String get driverId => 'ڈرائیور ID';

  @override
  String get youDoNotHavePermissionTo4 => 'آپ کو رپورٹس دیکھنے کی اجازت نہیں۔';

  @override
  String get sessionExpiredPleaseSignInAgain =>
      'سیشن ختم ہو گیا۔ براہ کرم دوبارہ سائن ان کریں۔';

  @override
  String get couldNotReachServerCheckYour =>
      'سرور تک رسائی نہیں ہو سکی۔ کنکشن چیک کر کے دوبارہ کوشش کریں۔';

  @override
  String get couldNotLoadThisReportTry =>
      'یہ رپورٹ لوڈ نہیں ہو سکی۔ دوبارہ کوشش کریں۔';

  @override
  String get reportType => 'رپورٹ کی قسم';

  @override
  String get dateRange => 'تاریخ کی مدت';

  @override
  String get emulatorSimulator => 'ایمولیٹر / سمیولیٹر';

  @override
  String get rootedAndroid => 'روٹ شدہ (Android)';

  @override
  String get jailbrokenIos => 'جیل بریک (iOS)';

  @override
  String get tamperSignals => 'چھیڑ چھاڑ کے اشارے';

  @override
  String get tlsPinningConfigured => 'TLS پننگ سیٹ ہے';

  @override
  String get platform => 'پلیٹ فارم';

  @override
  String get model => 'ماڈل';

  @override
  String get package => 'پیکیج';

  @override
  String get installer => 'انسٹالر';

  @override
  String get deviceId => 'ڈیوائس ID';

  @override
  String get environment2 => 'ماحول';

  @override
  String get supportEmailIsNotConfiguredFor =>
      'اس بلڈ میں سپورٹ ای میل سیٹ نہیں ہے۔';

  @override
  String get locationIsUsedWhileOnDuty =>
      'لوکیشن ڈیوٹی یا فعال ٹرپس کے دوران لائیو ٹریکنگ، راستہ، متوقع آمد اور حفاظت کے لیے استعمال ہوتی ہے۔ آپ کا رول اجازت دے تو بیک گراؤنڈ GPS سیٹنگز سے سنبھالا جا سکتا ہے۔ لوکیشن کی اجازت نہ دینے سے راستہ اور لائیو ٹریکنگ محدود ہو جاتے ہیں۔';

  @override
  String get actionsQueuedOfflineAttendanceFuelTrips =>
      'آف لائن قطار میں رکھے کام (حاضری، فیول، ٹرپس، معائنے، دستاویزات) کنکشن واپس آنے پر سنک ہو جاتے ہیں۔ زیر التوا یا ناکام آئٹمز دیکھنے کے لیے سیٹنگز سے سنک اور کنیکٹیویٹی کھولیں۔';

  @override
  String get tripAcceptedNavigateToPickup =>
      'ٹرپ قبول ہو گیا۔ پک اپ کی طرف جائیں۔';

  @override
  String get arrivedAtPickupNotifyPassengerTo =>
      'پک اپ پر پہنچ گئے۔ مسافر کو سوار ہونے کا کہیں۔';

  @override
  String get passengerOnboardNavigateToDropOff =>
      'مسافر سوار ہو گیا۔ ڈراپ آف کی طرف جائیں۔';

  @override
  String get tripCompletedSuccessfully => 'ٹرپ کامیابی سے مکمل ہو گیا۔';

  @override
  String get tripDeclined => 'ٹرپ مسترد کر دیا گیا۔';

  @override
  String get whyAreYouRejectingThisTrip => 'آپ یہ ٹرپ کیوں مسترد کر رہے ہیں؟';

  @override
  String get fare => 'کرایہ';

  @override
  String get source => 'ذریعہ';

  @override
  String get entered => 'داخل ہوئی';

  @override
  String get exited => 'باہر نکلی';

  @override
  String get sosAlert => 'SOS الرٹ';

  @override
  String get onlinePoweredBySheikhgoAi => 'آن لائن · SheikhGo AI کے ذریعے';

  @override
  String get toolsModeSheikhgoAi => 'ٹولز موڈ · SheikhGo AI';

  @override
  String get retrying => 'دوبارہ کوشش ہو رہی ہے…';

  @override
  String active2(Object p0) {
    return 'فعال ($p0)';
  }

  @override
  String get resolved => 'حل شدہ';

  @override
  String resolved2(Object p0) {
    return 'حل شدہ ($p0)';
  }

  @override
  String vehicle(Object p0) {
    return 'گاڑی #$p0';
  }

  @override
  String get operatorLabel => 'آپریٹر';

  @override
  String get phoneIsRequired => 'فون نمبر ضروری ہے';

  @override
  String get codeIsRequired => 'کوڈ ضروری ہے';

  @override
  String get atLeast6Characters => 'کم از کم 6 حروف';

  @override
  String get passwordsDoNotMatch => 'پاس ورڈ آپس میں نہیں ملتے';

  @override
  String customer(Object p0) {
    return 'کسٹمر #$p0';
  }

  @override
  String get noDriver => 'کوئی ڈرائیور نہیں';

  @override
  String get noVehicle => 'کوئی گاڑی نہیں';

  @override
  String noMatchesForTryAnotherSearch(Object p0) {
    return '“$p0” کے لیے کچھ نہیں ملا۔ کچھ اور تلاش کریں۔';
  }

  @override
  String get typeAtLeast2Characters => 'کم از کم 2 حروف لکھیں';

  @override
  String get noMatches => 'کچھ نہیں ملا';

  @override
  String get hereSWhatSOnYour => 'یہ رہا آپ کا آج کا شیڈول';

  @override
  String get fleetCommandOverview => 'فلیٹ کا مجموعی جائزہ۔';

  @override
  String viewAll2(Object p0) {
    return 'سب دیکھیں ($p0)';
  }

  @override
  String get viewAll3 => 'سب دیکھیں';

  @override
  String kmL(Object p0) {
    return '$p0 کلومیٹر/لیٹر';
  }

  @override
  String expired3(Object p0) {
    return 'ختم ہو گئی $p0';
  }

  @override
  String expiresInDays(Object p0, Object p1) {
    return '$p0 دن میں ختم ($p1)';
  }

  @override
  String expires(Object p0) {
    return 'ختم ہو گی $p0';
  }

  @override
  String get replace => 'تبدیل کریں';

  @override
  String get upload => 'اپ لوڈ کریں';

  @override
  String get currentVehicle => 'موجودہ گاڑی';

  @override
  String get vehicleTransferred => 'گاڑی منتقل ہو گئی';

  @override
  String get reassign => 'دوبارہ سونپیں';

  @override
  String get editDriver => 'ڈرائیور میں ترمیم';

  @override
  String get requiredLabel => 'ضروری';

  @override
  String get enterValidEmail => 'درست ای میل درج کریں';

  @override
  String get selectDate => 'تاریخ چنیں';

  @override
  String get saveChanges => 'تبدیلیاں محفوظ کریں';

  @override
  String get createDriver => 'ڈرائیور بنائیں';

  @override
  String get addYourFirstDriverToBuild =>
      'فہرست بنانے کے لیے اپنا پہلا ڈرائیور شامل کریں۔';

  @override
  String get driversWillAppearHereOnceAdded =>
      'فلیٹ میں شامل ہونے کے بعد ڈرائیورز یہاں نظر آئیں گے۔';

  @override
  String get updating => 'اپ ڈیٹ ہو رہا ہے…';

  @override
  String get tapDriverForProfileDocs =>
      'پروفائل اور دستاویزات کے لیے ڈرائیور پر ٹیپ کریں';

  @override
  String get driverSettlements => 'ڈرائیور سیٹلمنٹس';

  @override
  String get noSettlementsYet => 'ابھی کوئی سیٹلمنٹ نہیں';

  @override
  String expiresD(Object p0, Object p1) {
    return 'ختم ہو گی $p0 ($p1 دن)';
  }

  @override
  String get tripInsight => 'ٹرپ کی بصیرت';

  @override
  String get thisDriver => 'یہ ڈرائیور';

  @override
  String driver3(Object p0) {
    return 'ڈرائیور: $p0';
  }

  @override
  String get driverUnassigned2 => 'ڈرائیور: کوئی نہیں';

  @override
  String get fleet => 'فلیٹ';

  @override
  String filter3(Object p0) {
    return 'فلٹر ($p0)';
  }

  @override
  String get inactive2 => ' · غیر فعال';

  @override
  String get disconnected => 'منقطع';

  @override
  String get noSyncYet => 'ابھی سنک نہیں ہوا';

  @override
  String sAgo(Object p0) {
    return '$p0 سیکنڈ پہلے';
  }

  @override
  String get stopFollow => 'پیچھا بند کریں';

  @override
  String get followVehicle => 'گاڑی کا پیچھا کریں';

  @override
  String get pause => 'روکیں';

  @override
  String get replayFromStart => 'شروع سے دوبارہ چلائیں';

  @override
  String get play => 'چلائیں';

  @override
  String parking2(Object p0) {
    return 'پارکنگ ($p0)';
  }

  @override
  String stop2(Object p0) {
    return 'اسٹاپ ($p0)';
  }

  @override
  String get hideStopMarkers => 'اسٹاپ نشانات چھپائیں';

  @override
  String get showStopMarkers => 'اسٹاپ نشانات دکھائیں';

  @override
  String get playing => 'چل رہا ہے';

  @override
  String get finished => 'ختم';

  @override
  String get paused => 'رکا ہوا';

  @override
  String get freePan => 'آزاد حرکت';

  @override
  String get noTripsFound => 'کوئی ٹرپ نہیں ملا';

  @override
  String get noMotionTripsInThisRange => 'اس مدت میں چلنے والا کوئی ٹرپ نہیں';

  @override
  String get noTripsInThisRange => 'اس مدت میں کوئی ٹرپ نہیں';

  @override
  String get thereAreNoTripsForSelected => 'منتخب مدت کے لیے کوئی ٹرپ نہیں۔';

  @override
  String get tryAllOrChooseWiderDate => '\"سب\" آزمائیں یا لمبی مدت چنیں۔';

  @override
  String get notAssigned => 'سونپی نہیں گئی';

  @override
  String get trackerDetailsUnavailablePullToRetry =>
      'ٹریکر کی تفصیل دستیاب نہیں۔ دوبارہ کوشش کے لیے نیچے کھینچیں۔';

  @override
  String get trackerMayBeOfflineOrAwaiting =>
      'ٹریکر آف لائن ہو سکتا ہے یا پہلی لوکیشن کا منتظر ہے۔';

  @override
  String get followOn => 'پیچھا آن';

  @override
  String get followOff => 'پیچھا آف';

  @override
  String get tracker => 'ٹریکر';

  @override
  String get online2 => 'آن لائن';

  @override
  String get offline2 => 'آف لائن';

  @override
  String get following => 'پیچھا جاری';

  @override
  String get follow => 'پیچھا کریں';

  @override
  String get pickCustomDateTime => 'اپنی مرضی کی تاریخ اور وقت چنیں';

  @override
  String get onlyStopsInThisPeriodOpen =>
      'اس مدت میں صرف اسٹاپس ہیں — دیکھنے کے لیے \"سب دیکھیں\" کھولیں۔';

  @override
  String get noMotionTripsInThisPeriod => 'اس مدت میں چلنے والا کوئی ٹرپ نہیں۔';

  @override
  String get trip => 'ٹرپ';

  @override
  String get trips2 => 'ٹرپس';

  @override
  String get receiptSavedOfflineWillUploadWhen =>
      'رسید آف لائن محفوظ ہو گئی — آن لائن ہونے پر اپ لوڈ ہو گی';

  @override
  String get fuelReceiptUploaded => 'فیول رسید اپ لوڈ ہو گئی';

  @override
  String get saving => 'محفوظ ہو رہا ہے…';

  @override
  String get submitPumpOrder => 'پمپ آرڈر جمع کرائیں';

  @override
  String get scanning => 'اسکین ہو رہا ہے…';

  @override
  String get scanReceiptOcr => 'رسید اسکین کریں (OCR)';

  @override
  String get enterLiters => 'لیٹر درج کریں';

  @override
  String alerts2(Object p0) {
    return 'الرٹس: $p0';
  }

  @override
  String get alertsOffEditZoneToEnable =>
      'الرٹس بند ہیں — داخل/نکلنے کے الرٹس کے لیے زون میں ترمیم کریں۔';

  @override
  String get inside => 'اندر';

  @override
  String get outside => 'باہر';

  @override
  String get zoneNameIsRequired => 'زون کا نام ضروری ہے۔';

  @override
  String get noneSelectedZoneWillNotBe =>
      'کوئی منتخب نہیں — زون کی نگرانی نہیں ہو گی۔';

  @override
  String selected(Object p0) {
    return '$p0 منتخب';
  }

  @override
  String get selectAll => 'سب منتخب کریں';

  @override
  String get mapView => 'نقشہ منظر';

  @override
  String get listView => 'فہرست منظر';

  @override
  String get adjustFiltersOrTapNewZone =>
      'فلٹرز بدلیں یا نیا زون بنانے کے لیے \"نیا زون\" پر ٹیپ کریں۔';

  @override
  String get adjustFiltersOrAskAdminTo =>
      'فلٹرز بدلیں، یا ایڈمن سے زونز بنانے کو کہیں۔';

  @override
  String get inspectionSavedOfflineWillSyncWhen =>
      'معائنہ آف لائن محفوظ ہو گیا — آن لائن ہونے پر سنک ہو گا';

  @override
  String get inspectionSubmitted => 'معائنہ جمع ہو گیا';

  @override
  String get selectVehicle2 => 'گاڑی چنیں';

  @override
  String unread(Object p0) {
    return 'غیر پڑھے ($p0)';
  }

  @override
  String get unread2 => 'غیر پڑھے';

  @override
  String get customer2 => 'کسٹمر';

  @override
  String get noTripsMatchThisFilter => 'اس فلٹر سے کوئی ٹرپ نہیں ملا';

  @override
  String scoreRankOf(Object p0, Object p1, Object p2) {
    return 'اسکور $p0 · درجہ #$p1 از $p2';
  }

  @override
  String score(Object p0, Object p1) {
    return 'اسکور $p0 · $p1';
  }

  @override
  String areYouSureYouWantTo(Object p0) {
    return 'کیا آپ واقعی سائن آؤٹ کرنا چاہتے ہیں؟\n\n$p0';
  }

  @override
  String platformRole2(Object p0) {
    return '، پلیٹ فارم رول $p0';
  }

  @override
  String get profilePhoto => 'پروفائل تصویر';

  @override
  String avatarInitials(Object p0) {
    return 'نام کے ابتدائی حروف $p0';
  }

  @override
  String organization(Object p0) {
    return 'تنظیم #$p0';
  }

  @override
  String rows(Object p0, Object p1) {
    return '$p0 · $p1 ریکارڈ';
  }

  @override
  String rows2(Object p0) {
    return '$p0 ریکارڈ';
  }

  @override
  String get blockedOnThisDevice => 'اس ڈیوائس پر بند';

  @override
  String get deviceOk => 'ڈیوائس ٹھیک ہے';

  @override
  String get productionPolicyPreventsUseUntilIssues =>
      'مسائل حل ہونے تک پروڈکشن پالیسی استعمال کی اجازت نہیں دیتی';

  @override
  String get integrityChecksPassedForCurrentPolicy =>
      'موجودہ پالیسی کے مطابق تمام جانچ کامیاب';

  @override
  String get sendDetailsToSupport => 'تفصیل سپورٹ کو بھیجیں';

  @override
  String get emailUnavailableAskYourAdministrator =>
      'ای میل دستیاب نہیں — اپنے ایڈمنسٹریٹر سے پوچھیں';

  @override
  String get permissionsAndTrackingStatus => 'اجازتیں اور ٹریکنگ اسٹیٹس';

  @override
  String get howLocationIsUsedForTrips =>
      'ٹرپس کے لیے لوکیشن کیسے استعمال ہوتی ہے';

  @override
  String get viewQueueRetryFailedItems =>
      'قطار دیکھیں، ناکام آئٹمز دوبارہ بھیجیں';

  @override
  String get howOfflineActionsSync => 'آف لائن کام کیسے سنک ہوتے ہیں';

  @override
  String get notTracking => 'ٹریکنگ بند';

  @override
  String company(Object p0) {
    return 'کمپنی #$p0';
  }

  @override
  String get couldNotEnableNotificationsAllowPermission =>
      'نوٹیفکیشنز فعال نہیں ہو سکے۔ سسٹم سیٹنگز میں اجازت دیں، یا android/app/google-services.json شامل کر کے دوبارہ بلڈ کریں۔';

  @override
  String get never => 'کبھی نہیں';

  @override
  String get syncing => 'سنک ہو رہا ہے…';

  @override
  String get synchronizationInProgress => 'سنکرونائزیشن جاری ہے';

  @override
  String get trackingActive => 'ٹریکنگ جاری ہے';

  @override
  String get enterCurrentPassword => 'موجودہ پاس ورڈ درج کریں';

  @override
  String get enterNewPassword => 'نیا پاس ورڈ درج کریں';

  @override
  String get minimum8Characters => 'کم از کم 8 حروف';

  @override
  String get noDriverSettlementsYet => 'ابھی کوئی ڈرائیور سیٹلمنٹ نہیں';

  @override
  String get generateDraftsInErpSettlementsThis =>
      'ڈرافٹس ERP سیٹلمنٹس میں بنائیں — یہ فہرست صرف واجبات دیکھنے کے لیے ہے۔';

  @override
  String get settlementsWillAppearHereWhenPayroll =>
      'پے رول ڈرافٹس بننے پر سیٹلمنٹس یہاں نظر آئیں گی۔';

  @override
  String get noTripsYet => 'ابھی کوئی ٹرپ نہیں';

  @override
  String get noMatchingTrips => 'کوئی مماثل ٹرپ نہیں';

  @override
  String get assignedTripsWillShowUpHere =>
      'ڈسپیچ کی طرف سے سونپے گئے ٹرپس یہاں نظر آئیں گے۔';

  @override
  String get tryDifferentSearch => 'کچھ اور تلاش کریں۔';

  @override
  String get sosSentToDispatch => 'SOS ڈسپیچ کو بھیج دیا گیا۔';

  @override
  String sent(Object p0) {
    return 'بھیج دیا گیا ($p0)۔';
  }

  @override
  String get listening => 'سن رہا ہے…';

  @override
  String get tapToSpeak => 'بولنے کے لیے ٹیپ کریں';

  @override
  String get sending => 'بھیجا جا رہا ہے…';

  @override
  String get sendToDispatch => 'ڈسپیچ کو بھیجیں';

  @override
  String get tryAgain => 'دوبارہ کوشش کریں';

  @override
  String get vehicles => 'گاڑیاں';

  @override
  String get trips => 'ٹرپس';

  @override
  String get more => 'مزید';

  @override
  String get inbox => 'ان باکس';

  @override
  String get profile => 'پروفائل';

  @override
  String get drivers => 'ڈرائیورز';

  @override
  String get bookings => 'بکنگز';

  @override
  String get map => 'نقشہ';

  @override
  String get fuel => 'فیول';

  @override
  String get alerts => 'الرٹس';

  @override
  String get finance => 'فنانس';

  @override
  String get reports => 'رپورٹس';

  @override
  String get users => 'یوزرز';

  @override
  String get fuelAnalytics => 'فیول تجزیہ';

  @override
  String get assignments => 'اسائنمنٹس';

  @override
  String get maintenance => 'مینٹیننس';

  @override
  String get geofences => 'جیو فینسز';

  @override
  String get parking => 'پارکنگ';

  @override
  String get gpsTrips => 'GPS ٹرپس';

  @override
  String get gpsCommands => 'GPS کمانڈز';

  @override
  String get incidentCenter => 'واقعات کا مرکز';

  @override
  String get mileage => 'مائلیج';

  @override
  String get fleetAlerts => 'فلیٹ الرٹس';

  @override
  String get myEarnings => 'میری آمدنی';

  @override
  String get settlements => 'سیٹلمنٹس';

  @override
  String get help => 'مدد';

  @override
  String get fleetLiveMap => 'فلیٹ لائیو نقشہ';

  @override
  String get myTracking => 'میری ٹریکنگ';

  @override
  String get documents => 'دستاویزات';

  @override
  String get inspection => 'معائنہ';

  @override
  String get earnings => 'آمدنی';

  @override
  String get myPerformance => 'میری کارکردگی';

  @override
  String get timeline => 'ٹائم لائن';

  @override
  String get fatigueCheck => 'تھکاوٹ چیک';

  @override
  String get aiAssistant => 'AI اسسٹنٹ';

  @override
  String get aiInsights => 'AI بصیرت';

  @override
  String get support => 'سپورٹ';

  @override
  String get about => 'بارے میں';

  @override
  String debugTipBlockemulatorsEnv(Object p0, Object p1) {
    return 'ڈیبگ ٹپ: blockEmulators=$p0 ENV=$p1';
  }

  @override
  String get recheck => 'دوبارہ چیک کریں';

  @override
  String get criticalAlerts => 'اہم الرٹس';

  @override
  String get overSpeeding => 'تیز رفتاری';

  @override
  String get tryAsking => 'یہ پوچھ کر دیکھیں';

  @override
  String get shuffleSuggestions => 'نئی تجاویز';

  @override
  String get howCanIHelpYouToday => 'آج میں آپ کی کیا مدد کر سکتا ہوں؟';

  @override
  String get askAnythingAboutYourFleetVehicles =>
      'اپنے فلیٹ، گاڑیوں، ٹرپس، ڈرائیورز، الرٹس یا رپورٹس کے بارے میں کچھ بھی پوچھیں۔';

  @override
  String get sheikhgo => 'SheikhGo';

  @override
  String get beta => 'بیٹا';

  @override
  String get fleetSummary => 'فلیٹ کا خلاصہ';

  @override
  String vehicles2(Object p0) {
    return '$p0 گاڑیاں';
  }

  @override
  String get moving => 'چل رہی ہے';

  @override
  String get idle => 'رکی ہوئی (انجن آن)';

  @override
  String get clearFilters => 'فلٹرز صاف کریں';

  @override
  String get allClear => 'سب ٹھیک ہے!';

  @override
  String get noResolvedAlerts => 'کوئی حل شدہ الرٹ نہیں';

  @override
  String noAlerts(Object p0) {
    return 'کوئی $p0 الرٹ نہیں';
  }

  @override
  String get noMatchingAlerts => 'کوئی مماثل الرٹ نہیں';

  @override
  String critical(Object p0) {
    return 'اہم ($p0)';
  }

  @override
  String warning(Object p0) {
    return 'انتباہ ($p0)';
  }

  @override
  String info(Object p0) {
    return 'معلومات ($p0)';
  }

  @override
  String get back => 'واپس';

  @override
  String vehicles3(Object p0, Object p1) {
    return '$p0 • $p1 گاڑیاں';
  }

  @override
  String get noGpsCoordinatesForThisIncident =>
      'اس واقعے کے GPS کوآرڈینیٹس موجود نہیں۔';

  @override
  String geofence(Object p0) {
    return 'جیو فینس: $p0';
  }

  @override
  String get telemetry => 'ٹیلی میٹری';

  @override
  String get speedRecorded => 'ریکارڈ شدہ رفتار';

  @override
  String get speedLimit => 'حد رفتار';

  @override
  String get coordinates => 'کوآرڈینیٹس';

  @override
  String get detected => 'معلوم ہوا';

  @override
  String get vehicleDriver => 'گاڑی اور ڈرائیور';

  @override
  String get incidentTimeline => 'واقعے کی ٹائم لائن';

  @override
  String priorNotes(Object p0) {
    return 'پچھلے نوٹس: $p0';
  }

  @override
  String get dispatcherResolution => 'ڈسپیچر کا حل';

  @override
  String get resolutionNotes => 'حل کے نوٹس';

  @override
  String assignedToAssignmentIsIndependentOf(Object p0, Object p1) {
    return '$p0$p1 کو سونپا گیا — سونپنا تصدیق سے الگ ہے۔';
  }

  @override
  String get acknowledge => 'تصدیق کریں';

  @override
  String get assignAlert => 'الرٹ سونپیں';

  @override
  String get assigneeName => 'ذمہ دار کا نام';

  @override
  String get eGSara => 'مثلاً سارہ';

  @override
  String get assign => 'سونپیں';

  @override
  String assignedTo(Object p0) {
    return '$p0 کو سونپا گیا';
  }

  @override
  String get resolve => 'حل کریں';

  @override
  String get archive => 'آرکائیو';

  @override
  String get alert => 'الرٹ';

  @override
  String get forgotPassword => 'پاس ورڈ بھول گئے';

  @override
  String get resetViaPhone => 'فون کے ذریعے ری سیٹ';

  @override
  String get enterPhoneNumberOnYourDriver =>
      'اپنے ڈرائیور اکاؤنٹ والا فون نمبر درج کریں۔ اگر یہ ملتا ہے تو ہم ری سیٹ کوڈ بھیجیں گے۔';

  @override
  String get phone => 'فون';

  @override
  String get sendResetCode => 'ری سیٹ کوڈ بھیجیں';

  @override
  String get backToLogin => 'لاگ ان پر واپس';

  @override
  String get passwordUpdatedSignInWithYour =>
      'پاس ورڈ اپ ڈیٹ ہو گیا۔ نئے پاس ورڈ سے سائن ان کریں۔';

  @override
  String get resetPassword => 'پاس ورڈ ری سیٹ کریں';

  @override
  String get chooseNewPassword => 'نیا پاس ورڈ چنیں';

  @override
  String get enterResetCodeFromSmsAnd =>
      'SMS میں آیا ری سیٹ کوڈ درج کریں اور نیا پاس ورڈ چنیں۔';

  @override
  String get resetCode => 'ری سیٹ کوڈ';

  @override
  String get newPassword => 'نیا پاس ورڈ';

  @override
  String get confirmPassword => 'پاس ورڈ کی تصدیق';

  @override
  String get updatePassword => 'پاس ورڈ اپ ڈیٹ کریں';

  @override
  String get sessionExpired => 'سیشن ختم ہو گیا';

  @override
  String get yourSignInExpiredOrIs =>
      'آپ کا سائن ان ختم ہو گیا ہے یا درست نہیں رہا۔ فلیٹ کی نگرانی جاری رکھنے کے لیے دوبارہ سائن ان کریں۔';

  @override
  String get signInAgain => 'دوبارہ سائن ان کریں';

  @override
  String get driverAssigned => 'ڈرائیور سونپ دیا گیا';

  @override
  String get vehicleAssigned => 'گاڑی سونپ دی گئی';

  @override
  String get tripCreated => 'ٹرپ بن گیا';

  @override
  String get bookingConfirmed => 'بکنگ کی تصدیق ہو گئی';

  @override
  String get bookingDetail => 'بکنگ کی تفصیل';

  @override
  String get confirmBooking => 'بکنگ کی تصدیق کریں';

  @override
  String get driver => 'ڈرائیور';

  @override
  String get createOpsTrip => 'آپریشنز ٹرپ بنائیں';

  @override
  String get dispatchQueue => 'ڈسپیچ قطار';

  @override
  String get searchBookingCustomerRoute => 'بکنگ، کسٹمر، روٹ تلاش کریں…';

  @override
  String get noBookingsInQueue => 'قطار میں کوئی بکنگ نہیں';

  @override
  String get newOrFilteredBookingsWillAppear =>
      'نئی یا فلٹر شدہ بکنگز بننے پر یہاں نظر آئیں گی۔';

  @override
  String get assignDriver => 'ڈرائیور سونپیں';

  @override
  String get noDriversAvailable => 'کوئی ڈرائیور دستیاب نہیں';

  @override
  String get vehicleAlreadyAssigned => 'گاڑی پہلے سے سونپی ہوئی ہے';

  @override
  String isAssignedToReassigningWillTransfer(Object p0, Object p1, Object p2) {
    return '$p0 ($p1) $p2 کو سونپی ہوئی ہے۔ دوبارہ سونپنے سے یہ گاڑی منتخب ڈرائیور کو منتقل ہو جائے گی۔';
  }

  @override
  String get transfer => 'منتقل کریں';

  @override
  String get assignVehicle => 'گاڑی سونپیں';

  @override
  String get noVehiclesAvailable => 'کوئی گاڑی دستیاب نہیں';

  @override
  String get todaySTrips => 'آج کے ٹرپس';

  @override
  String get completed => 'مکمل';

  @override
  String get remaining => 'باقی';

  @override
  String get licSoon => 'لائسنس جلد ختم';

  @override
  String get licExpired => 'لائسنس ختم';

  @override
  String get fuelMo => 'فیول (ماہانہ)';

  @override
  String get maintMo => 'مینٹیننس (ماہانہ)';

  @override
  String get fuelToday => 'آج کا فیول';

  @override
  String get recentActivity => 'حالیہ سرگرمی';

  @override
  String get refresh => 'ریفریش';

  @override
  String get loadingActivity => 'سرگرمی لوڈ ہو رہی ہے…';

  @override
  String get noRecentActivityYet => 'ابھی کوئی حالیہ سرگرمی نہیں';

  @override
  String get tracking => 'ٹریکنگ';

  @override
  String get voice => 'آواز';

  @override
  String get liveMap => 'لائیو نقشہ';

  @override
  String get docs => 'دستاویزات';

  @override
  String get serverUnavailableCheckYourConnectionAnd =>
      'سرور دستیاب نہیں — کنکشن چیک کریں اور ریفریش کے لیے نیچے کھینچیں۔';

  @override
  String get viewYourTripAndAttendanceTimeline =>
      'اپنے ٹرپس اور حاضری کی ٹائم لائن دیکھیں';

  @override
  String get createTrip => 'ٹرپ بنائیں';

  @override
  String get assignVehicle2 => 'گاڑی سونپیں';

  @override
  String get liveTrips => 'جاری ٹرپس';

  @override
  String get availableDrivers => 'دستیاب ڈرائیورز';

  @override
  String get delayed => 'تاخیر';

  @override
  String get onDuty => 'ڈیوٹی پر';

  @override
  String get tripsToday => 'آج کے ٹرپس';

  @override
  String vehicles4(Object p0) {
    return '$p0 گاڑیاں';
  }

  @override
  String onlineTapToOpenMap(Object p0) {
    return '$p0 آن لائن · نقشہ کھولنے کے لیے ٹیپ کریں';
  }

  @override
  String get searchVehiclesDriversTripsBookings =>
      'گاڑیاں، ڈرائیورز، ٹرپس، بکنگز تلاش کریں...';

  @override
  String get plateDriverTripBooking => 'نمبر پلیٹ، ڈرائیور، ٹرپ، بکنگ…';

  @override
  String get viewFleet => 'فلیٹ دیکھیں';

  @override
  String get noVehiclesFlaggedRightNow => 'اس وقت کوئی گاڑی نشان زد نہیں';

  @override
  String get activeCompany => 'فعال کمپنی';

  @override
  String branch(Object p0) {
    return 'برانچ · $p0';
  }

  @override
  String get companySwitchingIsManagedFromYour =>
      'کمپنی بدلنا آپ کی تنظیم کی سیٹنگز سے ہوتا ہے۔';

  @override
  String get platformAdminShowingThisTenantS =>
      'پلیٹ فارم ایڈمن — اس کمپنی کا آپریشنل منظر دکھایا جا رہا ہے۔ کئی کمپنیوں کے KPIs اگلی ریلیز میں آئیں گے۔';

  @override
  String get fleetActivity => 'فلیٹ کی سرگرمی';

  @override
  String get viewReport => 'رپورٹ دیکھیں';

  @override
  String get totalVehicles => 'کل گاڑیاں';

  @override
  String updated(Object p0) {
    return 'اپ ڈیٹ $p0';
  }

  @override
  String get noVehiclesInFleet => 'فلیٹ میں کوئی گاڑی نہیں';

  @override
  String get addVehiclesToSeeLiveGps =>
      'لائیو GPS کی صورتحال اور ٹریکنگ ڈیٹا دیکھنے کے لیے گاڑیاں شامل کریں۔';

  @override
  String get liveFleetMap => 'لائیو فلیٹ نقشہ';

  @override
  String get openMap => 'نقشہ کھولیں';

  @override
  String movingIdle(Object p0, Object p1) {
    return '$p0 چل رہی · $p1 رکی ہوئی';
  }

  @override
  String get noLivePositionsYet => 'ابھی کوئی لائیو لوکیشن نہیں';

  @override
  String get aiCopilot => 'AI معاون';

  @override
  String get askAboutVehiclesTripsOrAlerts =>
      'گاڑیوں، ٹرپس یا الرٹس کے بارے میں پوچھیں…';

  @override
  String get askAi => 'AI سے پوچھیں';

  @override
  String get alertsRequiringAttention => 'توجہ طلب الرٹس';

  @override
  String get noOpenAlertsRequiringAttention => 'کوئی کھلا توجہ طلب الرٹ نہیں';

  @override
  String get fuelToday2 => 'فیول (آج)';

  @override
  String get driverAttendance => 'ڈرائیور حاضری';

  @override
  String get earningsThisWeek => 'اس ہفتے کی آمدنی';

  @override
  String get monthlyFuel => 'ماہانہ فیول';

  @override
  String today(Object p0) {
    return 'آج\n$p0';
  }

  @override
  String efficiency(Object p0) {
    return 'کارکردگی\n$p0';
  }

  @override
  String litersL(Object p0) {
    return 'لیٹر\n$p0 L';
  }

  @override
  String get noLiveTripsRightNow => 'اس وقت کوئی جاری ٹرپ نہیں';

  @override
  String get allScheduledTripsHaveDriverAnd =>
      'تمام طے شدہ ٹرپس کے پاس ڈرائیور اور گاڑی ہے';

  @override
  String get viewAll => 'سب دیکھیں';

  @override
  String cnicOnFile(Object p0) {
    return 'ریکارڈ میں شناختی کارڈ: $p0';
  }

  @override
  String get driverDocuments => 'ڈرائیور کی دستاویزات';

  @override
  String get vehicleDocuments => 'گاڑی کی دستاویزات';

  @override
  String get missing => 'موجود نہیں';

  @override
  String get expiring => 'ختم ہونے والی';

  @override
  String get expired => 'ختم شدہ';

  @override
  String get preview => 'پیش نظارہ';

  @override
  String get assignVehicleToUpload => 'اپ لوڈ کے لیے گاڑی سونپیں';

  @override
  String get couldNotOpenDocument => 'دستاویز نہیں کھل سکی';

  @override
  String get camera => 'کیمرہ';

  @override
  String get gallery => 'گیلری';

  @override
  String get documentUploaded => 'دستاویز اپ لوڈ ہو گئی';

  @override
  String get reassignVehicle => 'گاڑی دوبارہ سونپیں؟';

  @override
  String replaceWithAnotherVehicle(Object p0) {
    return '$p0 کی جگہ دوسری گاڑی دیں؟';
  }

  @override
  String get continueLabel => 'جاری رکھیں';

  @override
  String get unassignVehicle => 'گاڑی واپس لیں؟';

  @override
  String get thisDriverWillHaveNoAssigned =>
      'اس ڈرائیور کے پاس کوئی گاڑی نہیں رہے گی۔';

  @override
  String get unassign => 'واپس لیں';

  @override
  String get vehicleUnassigned => 'گاڑی واپس لے لی گئی';

  @override
  String get updateStatus => 'اسٹیٹس اپ ڈیٹ کریں';

  @override
  String status2(Object p0) {
    return 'اسٹیٹس → $p0';
  }

  @override
  String get available => 'دستیاب';

  @override
  String get onTrip => 'ٹرپ پر';

  @override
  String get offDuty => 'ڈیوٹی سے باہر';

  @override
  String get onLeave => 'چھٹی پر';

  @override
  String get suspended => 'معطل';

  @override
  String get documentsAndVerification => 'دستاویزات اور تصدیق';

  @override
  String get vehicleBranchAvailability => 'گاڑی، برانچ، دستیابی';

  @override
  String get recentVehicleTransfers => 'حالیہ گاڑی کی منتقلیاں';

  @override
  String get assignmentHistoryUnavailable => 'اسائنمنٹ ہسٹری دستیاب نہیں';

  @override
  String get noAssignmentHistoryYet => 'ابھی کوئی اسائنمنٹ ہسٹری نہیں';

  @override
  String get performanceUnavailable => 'کارکردگی دستیاب نہیں';

  @override
  String get noViolationsLoaded => 'کوئی خلاف ورزی لوڈ نہیں ہوئی';

  @override
  String get noViolationsOnRecord => 'ریکارڈ میں کوئی خلاف ورزی نہیں';

  @override
  String get noAttendanceLoaded => 'حاضری لوڈ نہیں ہوئی';

  @override
  String get noDocumentsLoaded => 'دستاویزات لوڈ نہیں ہوئیں';

  @override
  String get noDocumentsOnFile => 'ریکارڈ میں کوئی دستاویز نہیں';

  @override
  String get licenseExpiryIsRequired => 'لائسنس کی میعاد ضروری ہے';

  @override
  String get dateOfBirthIsRequired => 'تاریخ پیدائش ضروری ہے';

  @override
  String get driverUpdated => 'ڈرائیور اپ ڈیٹ ہو گیا';

  @override
  String get driverCreated => 'ڈرائیور بن گیا';

  @override
  String get firstName => 'پہلا نام *';

  @override
  String get lastName => 'آخری نام *';

  @override
  String get phone2 => 'فون *';

  @override
  String get email => 'ای میل *';

  @override
  String get licenseNumber => 'لائسنس نمبر *';

  @override
  String get licenseExpiry => 'لائسنس کی میعاد *';

  @override
  String get dateOfBirth => 'تاریخ پیدائش *';

  @override
  String get address => 'پتہ';

  @override
  String get emergencyContactName => 'ہنگامی رابطے کا نام';

  @override
  String get emergencyContactPhone => 'ہنگامی رابطے کا فون';

  @override
  String currentStatus(Object p0) {
    return 'موجودہ اسٹیٹس: $p0';
  }

  @override
  String get addDriver => 'ڈرائیور شامل کریں';

  @override
  String get searchNamePhonePlate => 'نام، فون، نمبر پلیٹ تلاش کریں…';

  @override
  String get noMatchingDrivers => 'کوئی مماثل ڈرائیور نہیں';

  @override
  String get tryAnotherStatusLicenseAlertOr =>
      'کوئی اور اسٹیٹس یا لائسنس الرٹ آزمائیں، یا تلاش صاف کریں۔';

  @override
  String get clearFilters2 => 'فلٹرز صاف کریں';

  @override
  String get noDriversYet => 'ابھی کوئی ڈرائیور نہیں';

  @override
  String get total => 'کل';

  @override
  String get gpsOnline => 'GPS آن لائن';

  @override
  String get pending => 'زیر التوا';

  @override
  String get incidents => 'واقعات';

  @override
  String expired2(Object p0) {
    return '$p0 ختم شدہ';
  }

  @override
  String expiring2(Object p0) {
    return '$p0 ختم ہونے والے';
  }

  @override
  String get roster => 'فہرست';

  @override
  String get topDrivers => 'بہترین ڈرائیورز';

  @override
  String get byRatingComplianceScore => 'ریٹنگ / تعمیل اسکور کے مطابق';

  @override
  String top(Object p0) {
    return 'ٹاپ $p0';
  }

  @override
  String get noRankingAvailableYetTopDrivers =>
      'ابھی کوئی درجہ بندی نہیں۔ بہترین ڈرائیورز میں GPS حفاظت (60%) اور تعمیل (40%) شامل ہیں، ERP کی طرح۔';

  @override
  String get ownerEarnings => 'مالک کی آمدنی';

  @override
  String get yourRemainingShare => 'آپ کا باقی حصہ';

  @override
  String tripGrossPkrDriverSharePkr(Object p0, Object p1) {
    return 'ٹرپ کی کل آمدنی PKR $p0 − ڈرائیور کا حصہ PKR $p1';
  }

  @override
  String get tripGross => 'ٹرپ کی کل آمدنی';

  @override
  String get driverShare => 'ڈرائیور کا حصہ';

  @override
  String get today2 => 'آج';

  @override
  String get thisWeek => 'اس ہفتے';

  @override
  String get thisMonth => 'اس مہینے';

  @override
  String get breakdown => 'تفصیل';

  @override
  String get completedTrips => 'مکمل ٹرپس';

  @override
  String get fuelCost => 'فیول کا خرچ';

  @override
  String get settlementsInRange => 'مدت کی سیٹلمنٹس';

  @override
  String get driverShareSource => 'ڈرائیور کے حصے کا ذریعہ';

  @override
  String get dailySplit => 'روزانہ تقسیم';

  @override
  String pkr(Object p0, Object p1, Object p2) {
    return '$p0$p1 · PKR $p2';
  }

  @override
  String get loading => 'لوڈ ہو رہا ہے…';

  @override
  String get tapToOpen => 'کھولنے کے لیے ٹیپ کریں';

  @override
  String get paid => 'ادا شدہ';

  @override
  String get last7Days => 'پچھلے 7 دن';

  @override
  String get last30Days => 'پچھلے 30 دن';

  @override
  String get allTime => 'تمام وقت';

  @override
  String get todayLabel => 'آج';

  @override
  String pkrThisWeek(Object p0) {
    return 'اس ہفتے PKR $p0';
  }

  @override
  String get distance => 'فاصلہ';

  @override
  String get hoursWorked => 'کام کے گھنٹے';

  @override
  String get allowancesRange => 'الاؤنسز (مدت)';

  @override
  String get evDocuments => 'EV اور دستاویزات';

  @override
  String get noElectricVehicleAssigned => 'کوئی الیکٹرک گاڑی سونپی نہیں گئی';

  @override
  String get batteryViewAppearsWhenYourActive =>
      'جب آپ کی فعال گاڑی الیکٹرک ہو تو بیٹری کا منظر نظر آتا ہے۔';

  @override
  String batteryEstKm(Object p0, Object p1) {
    return '$p0% بیٹری · اندازاً $p1 کلومیٹر';
  }

  @override
  String get noLiveBatteryReading => 'بیٹری کی کوئی لائیو ریڈنگ نہیں';

  @override
  String get rangeAlertPlanCharging => 'رینج الرٹ — چارجنگ کا منصوبہ بنائیں';

  @override
  String get chargingStations => 'چارجنگ اسٹیشنز';

  @override
  String couldNotLoadEvStatus(Object p0) {
    return 'EV اسٹیٹس لوڈ نہیں ہو سکا: $p0';
  }

  @override
  String get noExpiringDocumentsOnYourAssigned =>
      'آپ کی سونپی گئی گاڑی کی کوئی دستاویز ختم نہیں ہو رہی۔';

  @override
  String documents2(Object p0) {
    return 'دستاویزات: $p0';
  }

  @override
  String get fatigueMonitor => 'تھکاوٹ مانیٹر';

  @override
  String get couldNotLoadFatiguePrompt => 'تھکاوٹ کا سوال لوڈ نہیں ہو سکا';

  @override
  String get acknowledgedStayAlert => 'تصدیق ہو گئی — چوکس رہیں';

  @override
  String get fatigueAlert => 'تھکاوٹ الرٹ';

  @override
  String get noActiveFatiguePrompt => 'کوئی فعال تھکاوٹ سوال نہیں';

  @override
  String respondWithinS(Object p0) {
    return '$p0 سیکنڈ میں جواب دیں';
  }

  @override
  String get iAmAlert => 'میں چوکس ہوں';

  @override
  String isAssignedToContinueAndTransfer(Object p0, Object p1) {
    return '$p0 پہلے $p1 کو سونپی ہوئی ہے۔ جاری رکھ کر منتقل کریں؟';
  }

  @override
  String get unassignDriver => 'ڈرائیور ہٹائیں؟';

  @override
  String willBeRemovedFrom(Object p0, Object p1) {
    return '$p0 کو $p1 سے ہٹا دیا جائے گا۔';
  }

  @override
  String get driverUnassigned => 'ڈرائیور ہٹا دیا گیا';

  @override
  String get vehicleAssignments => 'گاڑی کی اسائنمنٹس';

  @override
  String assignedOpen(Object p0, Object p1) {
    return '$p0 سونپی گئیں · $p1 خالی';
  }

  @override
  String get searchVehicleOrDriver => 'گاڑی یا ڈرائیور تلاش کریں…';

  @override
  String get noVehiclesMatch => 'کوئی گاڑی نہیں ملی';

  @override
  String get tryAnotherFilterOrSearch => 'کوئی اور فلٹر یا تلاش آزمائیں۔';

  @override
  String get companyFilter => 'کمپنی فلٹر';

  @override
  String get liveMap2 => 'لائیو نقشہ';

  @override
  String get searchPlateNameDriver => 'نمبر پلیٹ، نام، ڈرائیور تلاش کریں…';

  @override
  String get filter => 'فلٹر';

  @override
  String get filterByCompany => 'کمپنی کے لحاظ سے فلٹر';

  @override
  String get defaultAllCompaniesCrossTenant => 'ڈیفالٹ: تمام کمپنیاں';

  @override
  String get allCompanies => 'تمام کمپنیاں';

  @override
  String get noCompaniesAvailable => 'کوئی کمپنی دستیاب نہیں۔';

  @override
  String vehicles5(Object p0, Object p1) {
    return '$p0 گاڑیاں$p1';
  }

  @override
  String get findVehicle => 'گاڑی تلاش کریں';

  @override
  String get refreshFit => 'ریفریش اور فِٹ';

  @override
  String get noVehiclesWithGpsPositions0 =>
      'GPS لوکیشن والی کوئی گاڑی نہیں (0 گاڑیاں)';

  @override
  String get zoomIn => 'زوم ان';

  @override
  String get zoomOut => 'زوم آؤٹ';

  @override
  String get mapType => 'نقشے کی قسم';

  @override
  String get searchVehicle => 'گاڑی تلاش کریں';

  @override
  String get previousTrip => 'پچھلا ٹرپ';

  @override
  String get stepBack => 'ایک قدم پیچھے';

  @override
  String get previousEvent => 'پچھلا واقعہ';

  @override
  String get nextEvent => 'اگلا واقعہ';

  @override
  String get stepForward => 'ایک قدم آگے';

  @override
  String get nextTrip => 'اگلا ٹرپ';

  @override
  String playbackSpeedX(Object p0) {
    return 'پلے بیک رفتار ${p0}x';
  }

  @override
  String get playbackSpeed => 'پلے بیک رفتار';

  @override
  String filter2(Object p0) {
    return 'فلٹر $p0';
  }

  @override
  String get noEventsInThisTrip => 'اس ٹرپ میں کوئی واقعہ نہیں';

  @override
  String get legend => 'علامات';

  @override
  String get travelled => 'طے شدہ';

  @override
  String get stopVisited => 'رکاوٹ مکمل';

  @override
  String get stopUpcoming => 'آنے والا اسٹاپ';

  @override
  String get route => 'راستہ';

  @override
  String get recenterVehicle => 'گاڑی کو درمیان میں لائیں';

  @override
  String get fitRoute => 'پورا راستہ دکھائیں';

  @override
  String get mapLayers => 'نقشے کی تہیں';

  @override
  String get standard => 'عام';

  @override
  String get satellite => 'سیٹلائٹ';

  @override
  String get needAtLeast2GpsPoints =>
      'چلانے کے لیے کم از کم 2 GPS پوائنٹس درکار ہیں';

  @override
  String get mapIsStillLoadingTryAgain =>
      'نقشہ ابھی لوڈ ہو رہا ہے۔ تھوڑی دیر میں دوبارہ کوشش کریں۔';

  @override
  String get noGpsPositionAvailableToCenter =>
      'درمیان میں لانے کے لیے کوئی GPS لوکیشن نہیں۔';

  @override
  String get maxRangeIs7Days => 'زیادہ سے زیادہ مدت 7 دن ہے۔';

  @override
  String get coordinatesCopied => 'کوآرڈینیٹس کاپی ہو گئے';

  @override
  String get noStopsInThisRange => 'اس مدت میں کوئی اسٹاپ نہیں';

  @override
  String stopsParking(Object p0) {
    return 'اسٹاپس اور پارکنگ ($p0)';
  }

  @override
  String get tripAnalytics => 'ٹرپ کا تجزیہ';

  @override
  String stopsParking2(Object p0) {
    return '$p0 اسٹاپس اور پارکنگ';
  }

  @override
  String get openListForAddressTimeAnd =>
      'پتہ، وقت اور دورانیہ کے لیے فہرست کھولیں';

  @override
  String get explainThisTrip => 'اس ٹرپ کی وضاحت کریں';

  @override
  String get close => 'بند کریں';

  @override
  String get tripSummary => 'ٹرپ کا خلاصہ';

  @override
  String get resolvingExactLocation => 'درست لوکیشن معلوم کی جا رہی ہے…';

  @override
  String get viewOnGoogleMaps => 'Google Maps پر دیکھیں';

  @override
  String get moreActions => 'مزید اختیارات';

  @override
  String get tripStatistics => 'ٹرپ کے اعداد و شمار';

  @override
  String get stopsParking3 => 'اسٹاپس اور پارکنگ';

  @override
  String get backToTripList => 'ٹرپ فہرست پر واپس';

  @override
  String get playFullRange => 'پوری مدت چلائیں';

  @override
  String get shareSummary => 'خلاصہ شیئر کریں';

  @override
  String get shareTripReport => 'ٹرپ رپورٹ شیئر کریں';

  @override
  String get exportGpx => 'GPX ایکسپورٹ';

  @override
  String get exportKml => 'KML ایکسپورٹ';

  @override
  String get exportCsv => 'CSV ایکسپورٹ';

  @override
  String get copyCoordinates => 'کوآرڈینیٹس کاپی کریں';

  @override
  String xKm(Object p0, Object p1) {
    return '${p0}x · $p1 کلومیٹر';
  }

  @override
  String get eventFilters => 'واقعات کے فلٹر';

  @override
  String get eventTimeline => 'واقعات کی ٹائم لائن';

  @override
  String stops(Object p0) {
    return '$p0 اسٹاپس';
  }

  @override
  String get motion => 'حرکت';

  @override
  String get stops2 => 'اسٹاپس';

  @override
  String get all => 'سب';

  @override
  String get loadingTrips => 'ٹرپس لوڈ ہو رہے ہیں...';

  @override
  String get showAllTrips => 'تمام ٹرپس دکھائیں';

  @override
  String get tripHistory => 'ٹرپ ہسٹری';

  @override
  String get gpsAccessRequired => 'GPS رسائی درکار ہے';

  @override
  String get youDoNotHavePermissionTo =>
      'آپ کو ٹرپ ہسٹری یا پلے بیک دیکھنے کی اجازت نہیں۔ ایڈمن سے GPS.View کی اجازت مانگیں۔';

  @override
  String get accessDenied => 'رسائی نہیں';

  @override
  String get loadingTrip => 'ٹرپ لوڈ ہو رہا ہے...';

  @override
  String get noGpsPointsForThisTrip => 'اس ٹرپ کے کوئی GPS پوائنٹس نہیں۔';

  @override
  String get backToTrips => 'ٹرپس پر واپس';

  @override
  String get yesterday => 'کل';

  @override
  String get last24Hours => 'پچھلے 24 گھنٹے';

  @override
  String get last3Days => 'پچھلے 3 دن';

  @override
  String get last6Hours => 'پچھلے 6 گھنٹے';

  @override
  String get customRange => 'اپنی مرضی کی مدت';

  @override
  String get duration => 'دورانیہ';

  @override
  String get avg => 'اوسط';

  @override
  String get max => 'زیادہ سے زیادہ';

  @override
  String get filterVehicles => 'گاڑیاں فلٹر کریں';

  @override
  String get ignition => 'اگنیشن';

  @override
  String get gpsSignal => 'GPS سگنل';

  @override
  String get clearAll => 'سب صاف کریں';

  @override
  String get apply => 'لاگو کریں';

  @override
  String driver2(Object p0) {
    return 'ڈرائیور: $p0';
  }

  @override
  String lastSeen(Object p0) {
    return 'آخری بار دیکھا گیا: $p0';
  }

  @override
  String get notReportingRecently => '⚠ حال میں رپورٹ نہیں کر رہی';

  @override
  String get view => 'دیکھیں ←';

  @override
  String get callDriver => 'ڈرائیور کو کال کریں';

  @override
  String get whatsappDriver => 'ڈرائیور کو WhatsApp کریں';

  @override
  String get emergencyContact => 'ہنگامی رابطہ';

  @override
  String get call => 'کال';

  @override
  String get whatsapp => 'WhatsApp';

  @override
  String get emergency => 'ہنگامی';

  @override
  String get noLiveGpsPositionYet => 'ابھی کوئی لائیو GPS لوکیشن نہیں';

  @override
  String get retryTrackerDetails => 'ٹریکر کی تفصیل دوبارہ لوڈ کریں';

  @override
  String get trackerDetailsFailedToLoad => 'ٹریکر کی تفصیل لوڈ نہیں ہو سکی۔';

  @override
  String get centerVehicle => 'گاڑی درمیان میں';

  @override
  String get fullScreen => 'پوری اسکرین';

  @override
  String get engineGpsCommands => 'انجن / GPS کمانڈز';

  @override
  String get exitFullScreen => 'پوری اسکرین سے باہر';

  @override
  String kmH(Object p0, Object p1) {
    return '$p0 · $p1 کلومیٹر فی گھنٹہ';
  }

  @override
  String get youDoNotHavePermissionTo2 =>
      'آپ کو پلے بیک ہسٹری دیکھنے کی اجازت نہیں۔ ایڈمن سے GPS.View کی اجازت مانگیں۔';

  @override
  String get playbackHistory => 'پلے بیک ہسٹری';

  @override
  String get selectPeriodReviewTripsThenOpen =>
      'مدت چنیں، ٹرپس دیکھیں، پھر نقشے کا پلیئر کھولیں۔';

  @override
  String get selectPeriod => 'مدت چنیں';

  @override
  String get recentTrips => 'حالیہ ٹرپس';

  @override
  String get viewPlayback => 'پلے بیک دیکھیں';

  @override
  String get customDateTime => 'اپنی مرضی کی تاریخ اور وقت';

  @override
  String available2(Object p0, Object p1) {
    return '$p0 $p1 دستیاب';
  }

  @override
  String kmTravelledDriving(Object p0, Object p1) {
    return '$p0 کلومیٹر طے · $p1 ڈرائیونگ';
  }

  @override
  String get lastActivity => 'آخری سرگرمی';

  @override
  String km(Object p0, Object p1) {
    return '$p0 کلومیٹر · $p1';
  }

  @override
  String kmAvg(Object p0, Object p1, Object p2) {
    return '$p0 کلومیٹر · $p1 · اوسط $p2';
  }

  @override
  String get noGpsHistory => 'کوئی GPS ہسٹری نہیں';

  @override
  String get noGpsPositionsWereRecordedFor =>
      'منتخب مدت میں اس گاڑی کی کوئی GPS لوکیشن ریکارڈ نہیں ہوئی۔';

  @override
  String get changeDateRange => 'تاریخ کی مدت بدلیں';

  @override
  String get couldNotLoadPlaybackHistory => 'پلے بیک ہسٹری لوڈ نہیں ہو سکی';

  @override
  String get takePhoto => 'تصویر لیں';

  @override
  String get chooseFromGallery => 'گیلری سے چنیں';

  @override
  String get removePhoto => 'تصویر ہٹائیں';

  @override
  String get addReceiptPhotoFirst => 'پہلے رسید کی تصویر شامل کریں';

  @override
  String get couldNotReadAmountsEnterDetails =>
      'رقم پڑھی نہیں جا سکی — تفصیل خود درج کریں';

  @override
  String ocrFilledFieldsConfidenceReviewBefore(Object p0) {
    return 'OCR نے خانے بھرے ($p0% یقین) — جمع کرانے سے پہلے چیک کریں';
  }

  @override
  String get selectVehicle => 'گاڑی چنیں';

  @override
  String get enterLitersOrderedAtPump => 'پمپ پر منگوائے گئے لیٹر درج کریں';

  @override
  String get receiptPhotoIsRequired => 'رسید کی تصویر ضروری ہے';

  @override
  String get checkOdometer => 'اوڈومیٹر چیک کریں';

  @override
  String saveAnyway(Object p0) {
    return '$p0\n\nپھر بھی محفوظ کریں؟';
  }

  @override
  String get edit => 'ترمیم';

  @override
  String get saveAnyway2 => 'پھر بھی محفوظ کریں';

  @override
  String get noVehiclesAvailableAssignVehicleTo =>
      'کوئی گاڑی دستیاب نہیں۔ پہلے کسی ٹرپ کے لیے گاڑی سونپیں۔';

  @override
  String get logLitersAtPump => 'پمپ پر لیٹر درج کریں';

  @override
  String get afterYouLeaveStationObdFuel =>
      'اسٹیشن سے نکلنے کے بعد OBD فیول لیول کو اس آرڈر سے ملایا جاتا ہے۔';

  @override
  String get litersOrdered => 'منگوائے گئے لیٹر';

  @override
  String get stationOptional => 'اسٹیشن (اختیاری)';

  @override
  String get fullReceipt => 'مکمل رسید';

  @override
  String get fuelType => 'فیول کی قسم';

  @override
  String get liters => 'لیٹر';

  @override
  String get priceLiter => 'قیمت / لیٹر';

  @override
  String get totalCost => 'کل خرچ';

  @override
  String get odometerReading => 'اوڈومیٹر ریڈنگ';

  @override
  String get stationName => 'اسٹیشن کا نام';

  @override
  String get eGPsoShellMain => 'مثلاً PSO شیل مین';

  @override
  String get uploadReceipt => 'رسید اپ لوڈ کریں';

  @override
  String get recentReceipts => 'حالیہ رسیدیں';

  @override
  String get noFuelReceiptsYet => 'ابھی کوئی فیول رسید نہیں۔';

  @override
  String get tapToPreviewCompressed => 'دیکھنے کے لیے ٹیپ کریں · کمپریس شدہ';

  @override
  String get addReceiptPhotoRequired => 'رسید کی تصویر شامل کریں (ضروری)';

  @override
  String get cameraOrGalleryAutoCompressed =>
      'کیمرہ یا گیلری · خود بخود کمپریس';

  @override
  String get receiptPreview => 'رسید کا پیش نظارہ';

  @override
  String get receipt => 'رسید';

  @override
  String get backgroundLocation => 'بیک گراؤنڈ لوکیشن';

  @override
  String get sheikhgoTrackingCollectsYourPreciseLocation =>
      'جب ٹرپ جاری ہو تو SheikhGo ٹریکنگ آپ کی درست لوکیشن جمع کرتی ہے، اس وقت بھی جب ایپ بیک گراؤنڈ میں ہو یا اسکرین بند ہو۔\n\nیہ صرف لائیو ٹرپ اور فلیٹ GPS ٹریکنگ کے لیے استعمال ہوتی ہے تاکہ ڈسپیچ آپ کی گاڑی کی لوکیشن دیکھ سکے۔ ٹریکنگ ختم کرنے پر لوکیشن شیئرنگ بند ہو جاتی ہے۔\n\nاگلی اسکرین پر \"ہر وقت اجازت دیں\" (یا Always) چنیں تاکہ ٹریکنگ ٹھیک سے جاری رہے۔';

  @override
  String get notNow => 'ابھی نہیں';

  @override
  String get deviceHealth => 'ڈیوائس کی صحت';

  @override
  String get commands => 'کمانڈز';

  @override
  String get deviceCommands => 'ڈیوائس کمانڈز';

  @override
  String get editZone => 'زون میں ترمیم';

  @override
  String sincePosition(Object p0, Object p1, Object p2) {
    return '$p0 از $p1 · لوکیشن $p2';
  }

  @override
  String get deleteZone => 'زون حذف کریں؟';

  @override
  String andItsAssignmentsAndAlertRules(Object p0) {
    return '\"$p0\" اور اس کی اسائنمنٹس اور الرٹ قواعد ہٹا دیے جائیں گے۔ پرانے الرٹس محفوظ رہیں گے۔';
  }

  @override
  String get delete => 'حذف کریں';

  @override
  String get deleteZone2 => 'زون حذف کریں';

  @override
  String get circle => 'دائرہ';

  @override
  String get polygon => 'کثیر الاضلاع';

  @override
  String get rect => 'مستطیل';

  @override
  String radiusM(Object p0) {
    return 'رداس: $p0 میٹر';
  }

  @override
  String get undoPoint => 'پوائنٹ واپس لیں';

  @override
  String get clearShape => 'شکل صاف کریں';

  @override
  String get zoneName => 'زون کا نام';

  @override
  String get category => 'قسم';

  @override
  String get vehiclesToWatch => 'نگرانی کے لیے گاڑیاں';

  @override
  String get alertOnEnter => 'داخل ہونے پر الرٹ';

  @override
  String get alertOnExit => 'نکلنے پر الرٹ';

  @override
  String get inactiveZonesAreNotMonitored =>
      'غیر فعال زونز کی نگرانی نہیں ہوتی۔';

  @override
  String get descriptionOptional => 'تفصیل (اختیاری)';

  @override
  String vehicles6(Object p0) {
    return 'گاڑیاں ($p0)';
  }

  @override
  String get done => 'ہو گیا';

  @override
  String get searchVehicles => 'گاڑیاں تلاش کریں';

  @override
  String get noVehiclesFound => 'کوئی گاڑی نہیں ملی۔';

  @override
  String get newZone => 'نیا زون';

  @override
  String get geofencingAddOnNotEnabled => 'جیو فینسنگ ایڈ آن فعال نہیں';

  @override
  String get checkAgain => 'دوبارہ چیک کریں';

  @override
  String get searchZones => 'زونز تلاش کریں';

  @override
  String get noGeofencesMatch => 'کوئی جیو فینس نہیں ملا';

  @override
  String get noGeofencesMatchCurrentFilters =>
      'موجودہ فلٹرز سے کوئی جیو فینس نہیں ملا۔';

  @override
  String get gpsCommands2 => 'GPS کمانڈز';

  @override
  String get deviceCommandsAreRestrictedToSuper =>
      'ڈیوائس کمانڈز صرف سپر ایڈمن کے لیے ہیں۔';

  @override
  String get selectVehicleToManageGpsCommands =>
      'GPS کمانڈز دور سے چلانے کے لیے گاڑی چنیں۔';

  @override
  String get noVehiclesWithGps => 'GPS والی کوئی گاڑی نہیں';

  @override
  String get fuelDashboard => 'فیول ڈیش بورڈ';

  @override
  String get openVehicleFuelTabForPer =>
      'ہر گاڑی کی ہسٹری کے لیے گاڑی ← فیول ٹیب کھولیں۔ ٹیلی میٹری دستیاب ہو تو چوری اور ری فِل کا پتہ GPS تجزیے سے چلتا ہے۔';

  @override
  String get mileageDashboard => 'مائلیج ڈیش بورڈ';

  @override
  String km2(Object p0) {
    return '$p0 کلومیٹر';
  }

  @override
  String avgDailyKm(Object p0) {
    return 'روزانہ اوسط: $p0 کلومیٹر';
  }

  @override
  String drivingMin(Object p0) {
    return 'ڈرائیونگ: $p0 منٹ';
  }

  @override
  String get openVehicleHistoryPlaybackForRoute =>
      'راستے کے حساب سے مائلیج اور ٹرپ رجحانات کے لیے گاڑی کی ہسٹری پلے بیک کھولیں۔';

  @override
  String get noGpsTripsInThisRange => 'اس مدت میں کوئی GPS ٹرپ نہیں';

  @override
  String get selectAnotherDateRangeOrPull =>
      'کوئی اور مدت چنیں یا ریفریش کے لیے نیچے کھینچیں۔';

  @override
  String min(Object p0) {
    return '$p0 منٹ';
  }

  @override
  String maxKmH(Object p0) {
    return 'زیادہ سے زیادہ $p0 کلومیٹر فی گھنٹہ';
  }

  @override
  String get jumpToLiveAlertQueuesFiltered =>
      'واقعے کی قسم کے مطابق لائیو الرٹ قطاروں پر جائیں۔';

  @override
  String get scopedFleetQueriesRunOnServer =>
      'محدود فلیٹ سوالات سرور پر چلتے ہیں۔ کھلی گفتگو کے لیے Copilot کھولیں۔';

  @override
  String get openAiCopilot => 'AI معاون کھولیں';

  @override
  String get vehicleInspection => 'گاڑی کا معائنہ';

  @override
  String complete(Object p0) {
    return 'مکمل: $p0';
  }

  @override
  String get odometerReading2 => 'اوڈومیٹر ریڈنگ';

  @override
  String get checklist => 'چیک لسٹ';

  @override
  String get pass => 'ٹھیک';

  @override
  String get warn => 'توجہ';

  @override
  String get fail => 'خراب';

  @override
  String get photos => 'تصاویر';

  @override
  String get signature => 'دستخط';

  @override
  String get clearSignature => 'دستخط صاف کریں';

  @override
  String get comments => 'تبصرے';

  @override
  String get submitInspection => 'معائنہ جمع کرائیں';

  @override
  String get noInspectionsYet => 'ابھی کوئی معائنہ نہیں';

  @override
  String get rejectionReason => 'مسترد کرنے کی وجہ';

  @override
  String get serviceRequest => 'سروس کی درخواست';

  @override
  String get openVehicle => 'گاڑی کھولیں';

  @override
  String get openWorkOrder => 'ورک آرڈر کھولیں';

  @override
  String get approve => 'منظور کریں';

  @override
  String get reject => 'مسترد کریں';

  @override
  String get convertToWorkOrder => 'ورک آرڈر میں بدلیں';

  @override
  String get workOrder => 'ورک آرڈر';

  @override
  String get partsUsed => 'استعمال شدہ پرزے';

  @override
  String get openServiceRequest => 'سروس کی درخواست کھولیں';

  @override
  String get startWork => 'کام شروع کریں';

  @override
  String get markCompleted => 'مکمل نشان زد کریں';

  @override
  String get missingMaintenanceRequestCreate =>
      'Maintenance.Request.Create کی اجازت نہیں';

  @override
  String get serviceRequestCreated => 'سروس کی درخواست بن گئی';

  @override
  String get missingMaintenanceWorkorderManage =>
      'Maintenance.WorkOrder.Manage کی اجازت نہیں';

  @override
  String get workOrderCreated => 'ورک آرڈر بن گیا';

  @override
  String get descriptionNeedsAtLeast10Characters =>
      'تفصیل کم از کم 10 حروف کی ہو';

  @override
  String get newServiceRequest => 'نئی سروس کی درخواست';

  @override
  String get requestType => 'درخواست کی قسم';

  @override
  String get priority => 'ترجیح';

  @override
  String get description => 'تفصیل';

  @override
  String get breakdownLocationOptional => 'خرابی کی جگہ (اختیاری)';

  @override
  String get createRequest => 'درخواست بنائیں';

  @override
  String get newWorkOrder => 'نیا ورک آرڈر';

  @override
  String get maintenanceType => 'مینٹیننس کی قسم';

  @override
  String get serviceType => 'سروس کی قسم';

  @override
  String get notesOptional => 'نوٹس (اختیاری)';

  @override
  String get createWorkOrder => 'ورک آرڈر بنائیں';

  @override
  String get request => 'درخواست';

  @override
  String get monthCost => 'ماہانہ خرچ';

  @override
  String requestsOpenPendingApproved(Object p0, Object p1, Object p2) {
    return 'درخواستیں · کھلی $p0 · زیر التوا $p1 · منظور $p2';
  }

  @override
  String workOrdersOpenInProgressDone(Object p0, Object p1, Object p2) {
    return 'ورک آرڈرز · کھلے $p0 · جاری $p1 · مکمل $p2';
  }

  @override
  String get predictiveAlerts => 'پیشگی الرٹس';

  @override
  String get upcomingServices => 'آنے والی سروسز';

  @override
  String get recentWorkOrders => 'حالیہ ورک آرڈرز';

  @override
  String get searchRequests => 'درخواستیں تلاش کریں…';

  @override
  String get noRequests => 'کوئی درخواست نہیں';

  @override
  String loadMore(Object p0, Object p1) {
    return 'مزید لوڈ کریں ($p0/$p1)';
  }

  @override
  String get searchWorkOrders => 'ورک آرڈرز تلاش کریں…';

  @override
  String get noWorkOrders => 'کوئی ورک آرڈر نہیں';

  @override
  String get searchSchedules => 'شیڈول تلاش کریں…';

  @override
  String get noSchedules => 'کوئی شیڈول نہیں';

  @override
  String get createWo => 'ورک آرڈر بنائیں';

  @override
  String workOrderCreated2(Object p0) {
    return 'ورک آرڈر #$p0 بن گیا';
  }

  @override
  String hello(Object p0) {
    return 'السلام علیکم، $p0';
  }

  @override
  String get thisFeatureIsComingSoon => 'یہ فیچر جلد آ رہا ہے۔';

  @override
  String get markedAllAsRead => 'سب پڑھا ہوا نشان زد';

  @override
  String get markAllRead => 'سب پڑھا ہوا کریں';

  @override
  String get system => 'سسٹم';

  @override
  String get noNotifications => 'کوئی نوٹیفکیشن نہیں';

  @override
  String get youAreAllCaughtUp => 'آپ نے سب دیکھ لیا ہے۔';

  @override
  String get pushNeedsFirebaseConfigAddAndroid =>
      'پش کے لیے Firebase کنفیگ درکار ہے: پیکیج com.sheikhgo.fleet کے لیے android/app/google-services.json شامل کریں، پھر دوبارہ بلڈ کریں۔ android/app/GOOGLE_SERVICES.md دیکھیں۔';

  @override
  String get googlePlayServicesIsRequiredFor =>
      'پش کے لیے Google Play Services ضروری ہیں۔ Google Play سسٹم امیج والا Android ایمولیٹر یا اصل ڈیوائس استعمال کریں، پھر سیٹنگز میں دوبارہ کوشش کریں۔';

  @override
  String couldNotSetUpPushNotifications(Object p0) {
    return 'پش نوٹیفکیشنز سیٹ اپ نہیں ہو سکے ($p0)۔ سیٹنگز میں ٹوگل دوبارہ آزمائیں۔';
  }

  @override
  String get tripDetail => 'ٹرپ کی تفصیل';

  @override
  String viewAlerts(Object p0) {
    return '$p0 الرٹس دیکھیں';
  }

  @override
  String get liveBoard => 'لائیو بورڈ';

  @override
  String get searchTripCustomerDriver => 'ٹرپ، کسٹمر، ڈرائیور تلاش کریں…';

  @override
  String get performanceScoreUnavailable => 'کارکردگی اسکور دستیاب نہیں';

  @override
  String get myPerformance2 => 'میری کارکردگی';

  @override
  String get fleetRank => 'فلیٹ میں درجہ';

  @override
  String get safety => 'حفاظت';

  @override
  String get fuelEfficiency => 'فیول کی بچت';

  @override
  String get onTimeDelivery => 'وقت پر پہنچانا';

  @override
  String get tripsInPeriod => 'مدت میں ٹرپس';

  @override
  String get overallScore => 'مجموعی اسکور';

  @override
  String get personalInformation => 'ذاتی معلومات';

  @override
  String get detailsFromYourAuthenticatedAccount =>
      'آپ کے تصدیق شدہ اکاؤنٹ سے تفصیلات۔';

  @override
  String get darkMode2 => 'ڈارک موڈ';

  @override
  String get openAppSettings => 'ایپ سیٹنگز کھولیں';

  @override
  String profileHeaderFor(Object p0, Object p1) {
    return '$p0$p1 کا پروفائل';
  }

  @override
  String get platformRole => 'پلیٹ فارم رول';

  @override
  String get viewDetails => 'تفصیل دیکھیں';

  @override
  String get activeOrganization => 'فعال تنظیم';

  @override
  String organizationRole(Object p0) {
    return 'تنظیم میں رول: $p0';
  }

  @override
  String get switchOrganization => 'تنظیم بدلیں';

  @override
  String get accountStatus => 'اکاؤنٹ اسٹیٹس';

  @override
  String get lastLogin => 'آخری لاگ ان';

  @override
  String get securityVerification => 'سیکیورٹی تصدیق';

  @override
  String get accountOverview => 'اکاؤنٹ کا خلاصہ';

  @override
  String get accountPreferences => 'اکاؤنٹ اور ترجیحات';

  @override
  String get nameContactAndRoleDetails => 'نام، رابطہ اور رول کی تفصیل';

  @override
  String get appSettings => 'ایپ سیٹنگز';

  @override
  String get trackingSyncAndPreferences => 'ٹریکنگ، سنک اور ترجیحات';

  @override
  String get rolesPermissionsAndDeviceSecurity =>
      'رولز، اجازتیں اور ڈیوائس سیکیورٹی';

  @override
  String get alertsAndNotificationCenter => 'الرٹس اور نوٹیفکیشن سینٹر';

  @override
  String get languageAndAppearance => 'زبان اور ظاہری شکل';

  @override
  String get themeAndLanguage => 'تھیم اور زبان';

  @override
  String get checkInAndHistory => 'حاضری اور ہسٹری';

  @override
  String get fuelHistory => 'فیول ہسٹری';

  @override
  String get operations => 'آپریشنز';

  @override
  String get supportAbout => 'سپورٹ اور معلومات';

  @override
  String get helpSupport => 'مدد اور سپورٹ';

  @override
  String get contactSupportOrReportIssue =>
      'سپورٹ سے رابطہ کریں یا مسئلہ رپورٹ کریں';

  @override
  String get howWeCollectAndUseYour =>
      'ہم آپ کا ڈیٹا کیسے جمع اور استعمال کرتے ہیں';

  @override
  String get appUsageTerms => 'ایپ استعمال کی شرائط';

  @override
  String get lookForNewerAppVersion => 'ایپ کا نیا ورژن تلاش کریں';

  @override
  String environment(Object p0) {
    return 'ماحول: $p0';
  }

  @override
  String get report => 'رپورٹ';

  @override
  String from(Object p0) {
    return 'از $p0';
  }

  @override
  String to(Object p0) {
    return 'تا $p0';
  }

  @override
  String get runReport => 'رپورٹ چلائیں';

  @override
  String get noRowsForThisDateRange => 'اس مدت کے لیے کوئی ریکارڈ نہیں۔';

  @override
  String get device => 'ڈیوائس';

  @override
  String get findings => 'نتائج';

  @override
  String get reRunChecks => 'دوبارہ جانچ کریں';

  @override
  String get youAreOfflineEmailAndPhone =>
      'آپ آف لائن ہیں۔ ای میل اور فون آپ کی ڈیوائس پر کھلتے ہیں؛ ایپ میں سنک کی مدد مقامی طور پر دستیاب ہے۔';

  @override
  String get getHelp => 'مدد لیں';

  @override
  String get contactSheikhgoSupportOrYourFleet =>
      'اکاؤنٹ، فلیٹ یا ٹریکنگ کے مسائل کے لیے SheikhGo سپورٹ یا اپنے فلیٹ ایڈمنسٹریٹر سے رابطہ کریں۔';

  @override
  String get contactSupport => 'سپورٹ سے رابطہ';

  @override
  String get callSupport => 'سپورٹ کو کال کریں';

  @override
  String get reportProblem => 'مسئلہ رپورٹ کریں';

  @override
  String get guides => 'رہنمائی';

  @override
  String get gpsTrackingHelp => 'GPS اور ٹریکنگ مدد';

  @override
  String get gpsTracking => 'GPS اور ٹریکنگ';

  @override
  String get offlineSyncHelp => 'آف لائن سنک مدد';

  @override
  String get offlineSynchronization => 'آف لائن سنکرونائزیشن';

  @override
  String get faqs => 'عام سوالات';

  @override
  String get legal => 'قانونی';

  @override
  String couldNotOpenEmailAppFor(Object p0) {
    return '$p0 کے لیے ای میل ایپ نہیں کھل سکی';
  }

  @override
  String couldNotStartCallTo(Object p0) {
    return '$p0 کو کال نہیں ہو سکی';
  }

  @override
  String get pushNotificationsTurnedOff => 'پش نوٹیفکیشنز بند ہو گئے';

  @override
  String get pushNotificationsEnabled => 'پش نوٹیفکیشنز فعال ہو گئے';

  @override
  String get manageYourAccountAppAndTracking =>
      'اپنے اکاؤنٹ، ایپ اور ٹریکنگ کی ترجیحات سنبھالیں۔';

  @override
  String get quickSettings => 'فوری سیٹنگز';

  @override
  String get accountSecurity => 'اکاؤنٹ اور سیکیورٹی';

  @override
  String get updateYourAccountPassword => 'اپنے اکاؤنٹ کا پاس ورڈ بدلیں';

  @override
  String get biometricLock2 => 'بایومیٹرک لاک';

  @override
  String get useFaceIdFingerprintToOpen =>
      'ایپ کھولنے کے لیے Face ID / فنگر پرنٹ استعمال کریں';

  @override
  String get securityCenter => 'سیکیورٹی سینٹر';

  @override
  String get deviceAppAndAccountSecurity =>
      'ڈیوائس، ایپ اور اکاؤنٹ کی سیکیورٹی';

  @override
  String get trackingSynchronization => 'ٹریکنگ اور سنکرونائزیشن';

  @override
  String get deviceConnectivity => 'ڈیوائس کنیکٹیویٹی';

  @override
  String get synchronizationStatusAndDataQueue => 'سنک اسٹیٹس اور ڈیٹا قطار';

  @override
  String get synced => 'سنک شدہ';

  @override
  String get failed => 'ناکام';

  @override
  String lastSuccessfulSync(Object p0) {
    return 'آخری کامیاب سنک: $p0';
  }

  @override
  String get locationGps => 'لوکیشن اور GPS';

  @override
  String get tripsRoutesAndActivityHistory => 'ٹرپس، راستے اور سرگرمی کی ہسٹری';

  @override
  String get clockInClockOutAndWork => 'حاضری / چھٹی اور کام کے گھنٹے';

  @override
  String get supportInformation => 'سپورٹ اور معلومات';

  @override
  String get getHelpContactSupportOrReport =>
      'مدد لیں، سپورٹ سے رابطہ کریں یا مسئلہ رپورٹ کریں';

  @override
  String get appUsageTermsAndUserResponsibilities =>
      'ایپ استعمال کی شرائط اور صارف کی ذمہ داریاں';

  @override
  String sheikhgoNexus(Object p0) {
    return '$p0 (SheikhGo Nexus)';
  }

  @override
  String get passwordChangedSuccessfully => 'پاس ورڈ کامیابی سے بدل گیا';

  @override
  String get currentPassword => 'موجودہ پاس ورڈ';

  @override
  String get newPassword2 => 'نیا پاس ورڈ';

  @override
  String get confirmNewPassword => 'نئے پاس ورڈ کی تصدیق';

  @override
  String get updatePassword2 => 'پاس ورڈ اپ ڈیٹ کریں';

  @override
  String get updateRequired => 'اپ ڈیٹ ضروری ہے';

  @override
  String versionIsRequiredToContinueUsing(Object p0) {
    return 'SheikhGo ٹریکنگ استعمال جاری رکھنے کے لیے ورژن $p0 ضروری ہے۔ براہ کرم ایپ اسٹور سے ایپ اپ ڈیٹ کریں۔';
  }

  @override
  String get updateNow => 'ابھی اپ ڈیٹ کریں';

  @override
  String versionIsAvailable(Object p0) {
    return 'ورژن $p0 دستیاب ہے';
  }

  @override
  String get update => 'اپ ڈیٹ';

  @override
  String gross(Object p0) {
    return 'کل $p0';
  }

  @override
  String get noActivityYet => 'ابھی کوئی سرگرمی نہیں';

  @override
  String get reasonForRejection => 'مسترد کرنے کی وجہ';

  @override
  String get acceptTrip => 'ٹرپ قبول کریں';

  @override
  String get arrivedAtPickup => 'پک اپ پر پہنچ گئے';

  @override
  String get startTrip => 'ٹرپ شروع کریں';

  @override
  String get completeTrip => 'ٹرپ مکمل کریں';

  @override
  String get pickup => 'پک اپ';

  @override
  String get dropOff => 'ڈراپ آف';

  @override
  String get rejectTrip => 'ٹرپ مسترد کریں';

  @override
  String get searchTrips => 'ٹرپس تلاش کریں';

  @override
  String get mapNeedsLocation => 'نقشے کو لوکیشن درکار ہے';

  @override
  String get microphonePermissionIsNeededForVoice =>
      'وائس کمانڈز کے لیے مائیکروفون کی اجازت درکار ہے۔';

  @override
  String get speechRecognitionIsNotAvailableOn =>
      'اس ڈیوائس پر آواز کی پہچان دستیاب نہیں۔';

  @override
  String get sayOrTypeMessageFirst => 'پہلے پیغام بولیں یا لکھیں۔';

  @override
  String get savedOfflineWillSyncWhenConnected =>
      'آف لائن محفوظ ہو گیا — کنکشن ملنے پر سنک ہو جائے گا۔';

  @override
  String get voiceCommands => 'وائس کمانڈز';

  @override
  String get preparingMicrophone => 'مائیکروفون تیار ہو رہا ہے…';

  @override
  String get speakInArabicEnglishOrGerman =>
      'ڈسپیچ پیغام یا الرٹ بھیجنے کے لیے عربی، انگریزی یا جرمن میں بولیں۔ جہاں ممکن ہو ڈیوائس پر ہی آواز کی پہچان استعمال ہوتی ہے۔';

  @override
  String get recognitionLanguage => 'پہچان کی زبان';

  @override
  String get sendAs => 'بطور بھیجیں';

  @override
  String get auto => 'خودکار';

  @override
  String get message => 'پیغام';

  @override
  String get transcript => 'تحریر';

  @override
  String get editBeforeSending => 'بھیجنے سے پہلے ترمیم کریں';

  @override
  String get clear => 'صاف کریں';

  @override
  String status3(Object p0) {
    return 'اسٹیٹس: $p0';
  }

  @override
  String get languageUrdu => 'اردو';

  @override
  String get gpsBacklogHint =>
      'یہ پوائنٹس آف لائن ہونے یا سرور مصروف ہونے کے دوران ریکارڈ ہوئے۔ یہ خود بخود اپ لوڈ ہو جائیں گے؛ آپ ابھی بھی اپ لوڈ کر سکتے ہیں۔';

  @override
  String get uploadNow => 'ابھی اپ لوڈ کریں';

  @override
  String get sosSendTitle => 'SOS بھیجیں؟';

  @override
  String get sosSendBody =>
      'اس سے ایڈمن، فلیٹ مینیجرز اور قریب ترین تصدیق شدہ ٹیم کو آپ کی لائیو لوکیشن کے ساتھ اطلاع جائے گی۔';

  @override
  String get sosSend => 'SOS بھیجیں';

  @override
  String get sosTitle => 'ہنگامی SOS';

  @override
  String get sosIntro =>
      'صرف حقیقی ہنگامی صورت میں دبائیں۔ مدد آپ کی GPS رفتار اور حالیہ راستے کے ساتھ خود بخود بھیجی جاتی ہے۔';

  @override
  String get sosButton => 'SOS';

  @override
  String get sosCallDispatch => 'ڈسپیچ کو کال کریں';

  @override
  String get sosTextDispatch => 'ڈسپیچ کو میری لوکیشن میسج کریں';

  @override
  String get sosCallEmergency => 'ایمرجنسی سروسز کو کال کریں (112)';

  @override
  String get sosHelpOnTheWay => 'مدد راستے میں ہے';

  @override
  String sosTeam(String name) {
    return 'ٹیم: $name';
  }

  @override
  String sosEta(int minutes) {
    return 'متوقع آمد: ~$minutes منٹ';
  }

  @override
  String get attendanceRequestCorrection => 'درستگی کی درخواست';

  @override
  String get attendanceCorrectionHint => 'بتائیں کیا درستگی درکار ہے';

  @override
  String get submit => 'جمع کرائیں';

  @override
  String get save => 'محفوظ کریں';

  @override
  String get attendanceCorrectionSubmitted => 'درستگی کی درخواست جمع ہو گئی';

  @override
  String get attendanceToday => 'آج کی حاضری';

  @override
  String get attendanceLocationVerified => 'حاضری کے وقت لوکیشن کی تصدیق ہوئی';

  @override
  String get attendanceOverview => 'خلاصہ';

  @override
  String get attendanceHistory => 'ہسٹری';

  @override
  String attendanceCorrectTitle(String name) {
    return 'درستگی · $name';
  }

  @override
  String get attendancePresent => 'حاضر';

  @override
  String get attendanceAbsent => 'غیر حاضر';

  @override
  String get attendanceLate => 'تاخیر سے';

  @override
  String get attendanceNotes => 'نوٹس';

  @override
  String get attendanceUpdated => 'حاضری اپ ڈیٹ ہو گئی';

  @override
  String get teamAttendance => 'ٹیم کی حاضری';

  @override
  String get attendanceNoDrivers => 'اس تاریخ کے لیے کوئی ڈرائیور نہیں';

  @override
  String get myTrips => 'میرے ٹرپس';

  @override
  String get tripNotFound => 'ٹرپ نہیں ملا';

  @override
  String get tripDetails => 'ٹرپ کی تفصیل';

  @override
  String get tripAlreadyCompleted => 'یہ ٹرپ پہلے ہی مکمل ہو چکا ہے۔';

  @override
  String get tripNavigate => 'راستہ دکھائیں';

  @override
  String get relativeJustNow => 'ابھی';

  @override
  String relativeMinutesAgo(int count) {
    return '$count منٹ پہلے';
  }

  @override
  String relativeHoursAgo(int count) {
    return '$count گھنٹے پہلے';
  }

  @override
  String relativeDaysAgo(int count) {
    return '$count دن پہلے';
  }

  @override
  String get settings => 'سیٹنگز';

  @override
  String get account => 'اکاؤنٹ';

  @override
  String get appearance => 'ظاہری شکل';

  @override
  String get security => 'سیکیورٹی';

  @override
  String get activity => 'سرگرمی';

  @override
  String get appSection => 'ایپ';

  @override
  String get darkMode => 'ڈارک موڈ';

  @override
  String get darkModeSubtitle => 'ڈارک تھیم پر جائیں';

  @override
  String get language => 'زبان';

  @override
  String get languageSubtitle => 'ایپ کی زبان';

  @override
  String get languageEnglish => 'English';

  @override
  String get languageArabic => 'العربية';

  @override
  String get biometricLock => 'بایومیٹرک لاک';

  @override
  String get biometricLockSubtitle =>
      'ایپ کھولنے کے لیے Face ID / فنگر پرنٹ ضروری';

  @override
  String get biometricUnavailable => 'اس ڈیوائس پر بایومیٹرکس دستیاب نہیں';

  @override
  String get biometricEnableFailed => 'بایومیٹرک لاک آن نہیں ہو سکا';

  @override
  String get unlockTitle => 'SheikhGo ٹریکنگ کھولیں';

  @override
  String get unlockSubtitle => 'جاری رکھنے کے لیے تصدیق کریں';

  @override
  String get unlockAction => 'کھولیں';

  @override
  String get unlockSignOut => 'سائن آؤٹ';

  @override
  String get offlineQueue => 'سنک اور کنیکٹیویٹی';

  @override
  String get offlineQueueSubtitle => 'زیر التوا، سنک شدہ اور ناکام آئٹمز';

  @override
  String get syncConnectivity => 'سنک اور کنیکٹیویٹی';

  @override
  String get syncConnectivitySubtitle => 'زیر التوا، سنک شدہ اور ناکام آئٹمز';

  @override
  String syncPendingSubtitle(int count) {
    return '$count کام زیر التوا';
  }

  @override
  String get notificationsSection => 'نوٹیفکیشنز';

  @override
  String get securityPrivacy => 'سیکیورٹی اور پرائیویسی';

  @override
  String get securityPermissions => 'سیکیورٹی اور اجازتیں';

  @override
  String get securityPermissionsSubtitle => 'آپ کے اکاؤنٹ کے رولز اور رسائی';

  @override
  String get securityPermissionsFootnote =>
      'رسائی آپ کی کمپنی کا ایڈمنسٹریٹر دیتا ہے۔ سرور ہر درخواست پر اجازتیں چیک کرتا ہے۔';

  @override
  String securityLevelHint(String level) {
    return 'رسائی کا لیول: $level';
  }

  @override
  String get rolesSection => 'رولز';

  @override
  String get permissionCategories => 'اجازتوں کی اقسام';

  @override
  String get securityDiagnostics => 'سیکیورٹی جانچ';

  @override
  String get securityDiagnosticsSubtitle => 'روٹ، جیل بریک، ایمولیٹر، پننگ';

  @override
  String get locationTracking => 'لوکیشن اور ٹریکنگ';

  @override
  String get locationTrackingSubtitle => 'اجازتیں، اسٹیٹس اور بیٹری کی رہنمائی';

  @override
  String get locationTrackingActive => 'لائیو ٹریکنگ چل رہی ہے';

  @override
  String get locationTrackingIdle => 'اس ڈیوائس پر ٹریکنگ بند ہے';

  @override
  String get locationPermissions => 'اجازتیں';

  @override
  String get locationWhenInUse => 'استعمال کے دوران';

  @override
  String get locationAlways => 'ہمیشہ (بیک گراؤنڈ)';

  @override
  String get locationServices => 'ڈیوائس لوکیشن';

  @override
  String get onLabel => 'آن';

  @override
  String get offLabel => 'آف';

  @override
  String get openSystemSettings => 'سسٹم سیٹنگز کھولیں';

  @override
  String get trackingStatus => 'ٹریکنگ اسٹیٹس';

  @override
  String get status => 'اسٹیٹس';

  @override
  String get active => 'فعال';

  @override
  String get inactive => 'غیر فعال';

  @override
  String get lastUpdate => 'آخری اپ ڈیٹ';

  @override
  String get notAvailable => 'دستیاب نہیں';

  @override
  String get vehicleIdLabel => 'گاڑی';

  @override
  String get queuedPoints => 'قطار میں GPS پوائنٹس';

  @override
  String get batteryGuidance => 'بیٹری کی رہنمائی';

  @override
  String get batteryGuidanceBody =>
      'ڈیوٹی کے دوران لوکیشن کو \'ہمیشہ\' پر رکھیں۔ SheikhGo کے لیے سخت بیٹری سیور استعمال نہ کریں۔ لو پاور موڈ صرف تب استعمال کریں جب ڈسپیچ تصدیق کرے کہ ٹریکنگ رک سکتی ہے۔';

  @override
  String get openLiveMap => 'لائیو نقشہ کھولیں';

  @override
  String get trackingMandatoryHint =>
      'فعال ٹرپس کے لیے لائیو ٹریکنگ لازمی ہے۔ کمپنی ٹریکنگ روکنی ہو تو ڈسپیچ سے رابطہ کریں۔';

  @override
  String get stopTracking => 'ٹریکنگ بند کریں';

  @override
  String get profileAccount => 'پروفائل اور اکاؤنٹ';

  @override
  String get appInformation => 'ایپ کی معلومات';

  @override
  String get offlineBannerOffline => 'آپ آف لائن ہیں';

  @override
  String offlineBannerQueued(int count) {
    return '$count قطار میں';
  }

  @override
  String offlineBannerGpsQueued(int count) {
    return '$count GPS پوائنٹس اپ لوڈ کے منتظر';
  }

  @override
  String offlineBannerPending(int count) {
    return '$count کام سنک کے منتظر';
  }

  @override
  String get sync => 'سنک';

  @override
  String get syncNow => 'ابھی سنک کریں';

  @override
  String syncedItems(int count) {
    return '$count آئٹمز سنک ہو گئے';
  }

  @override
  String get online => 'آن لائن';

  @override
  String get offline => 'آف لائن';

  @override
  String get offlineOnlineHint =>
      'کنکشن ملتے ہی زیر التوا کام خود بخود سنک ہو جاتے ہیں';

  @override
  String get offlineOfflineHint =>
      'کنکشن واپس آنے تک کام فون میں محفوظ رہتے ہیں';

  @override
  String pendingSection(int count) {
    return 'زیر التوا ($count)';
  }

  @override
  String get nothingPending => 'سنک کے لیے کچھ باقی نہیں۔';

  @override
  String get conflictsSection => 'تنازعات (جائزہ ضروری)';

  @override
  String get conflictsHint =>
      'دوبارہ کنکشن کے بعد سرور نے انہیں مسترد کر دیا۔ ERP میں حالت چیک کرنے کے بعد ہٹا دیں۔';

  @override
  String get retry => 'دوبارہ کوشش';

  @override
  String get retryAllFailed => 'تمام ناکام دوبارہ بھیجیں';

  @override
  String get retryStarted => 'دوبارہ کوشش شروع — باقی آئٹمز چیک کریں';

  @override
  String get signOut => 'سائن آؤٹ';

  @override
  String get signOutConfirmTitle => 'سائن آؤٹ';

  @override
  String get signOutConfirmBody => 'کیا آپ واقعی سائن آؤٹ کرنا چاہتے ہیں؟';

  @override
  String get cancel => 'منسوخ';

  @override
  String environmentLabel(String env) {
    return 'ماحول: $env';
  }

  @override
  String get changePassword => 'پاس ورڈ تبدیل کریں';

  @override
  String get pushNotifications => 'پش نوٹیفکیشنز';

  @override
  String get pushNotificationsOn => 'ٹرپ الرٹس اور ڈسپیچ پیغامات';

  @override
  String get pushNotificationsOff => 'بند — آپ کو پش الرٹس نہیں ملیں گے';

  @override
  String get dismissWarning => 'انتباہ بند کریں';

  @override
  String get securityStatus => 'سیکیورٹی جانچ';

  @override
  String get securityStatusSubtitle => 'روٹ، جیل بریک، ایمولیٹر، پننگ';

  @override
  String get backgroundGps => 'لوکیشن اور ٹریکنگ';

  @override
  String get backgroundGpsSubtitle => 'اجازتیں، اسٹیٹس اور بیٹری کی رہنمائی';

  @override
  String get backgroundGpsStopped => 'بیک گراؤنڈ GPS بند ہو گیا';

  @override
  String get activityTimeline => 'سرگرمی کی ٹائم لائن';

  @override
  String get activityTimelineSubtitle => 'اپنے ٹرپس اور حاضری کی ہسٹری دیکھیں';

  @override
  String get attendance => 'حاضری';

  @override
  String get attendanceSubtitle => 'حاضری لگائیں / چھٹی';

  @override
  String get privacyPolicy => 'پرائیویسی پالیسی';

  @override
  String get termsOfService => 'شرائط و ضوابط';

  @override
  String get version => 'ایپ ورژن';

  @override
  String get checkForUpdates => 'اپ ڈیٹ چیک کریں';

  @override
  String get openInBrowser => 'براؤزر میں کھولیں';

  @override
  String get viewHostedVersion => 'آن لائن ورژن دیکھیں';

  @override
  String legalEffectiveDate(String date) {
    return 'مؤثر تاریخ $date';
  }

  @override
  String get termsShort => 'شرائط';

  @override
  String get privacyShort => 'پرائیویسی';

  @override
  String get clockedInSuccess => 'حاضری کامیابی سے لگ گئی';

  @override
  String get clockedOutSuccess => 'چھٹی کامیابی سے درج ہو گئی';

  @override
  String get noAttendanceRecords => 'حاضری کا کوئی ریکارڈ نہیں';

  @override
  String get checkIn => 'حاضری لگائیں';

  @override
  String get checkOut => 'چھٹی کریں';

  @override
  String get checkInCaps => 'حاضری لگائیں';

  @override
  String get checkOutCaps => 'چھٹی کریں';

  @override
  String get checkedIn => 'حاضری لگ گئی';

  @override
  String get notCheckedIn => 'حاضری نہیں لگی';

  @override
  String get stopTrackingTitle => 'بیک گراؤنڈ GPS بند کریں؟';

  @override
  String get stopTrackingBody =>
      'جب تک آپ دوبارہ ٹریکنگ شروع نہیں کرتے، ڈسپیچ کے ساتھ لائیو لوکیشن شیئر نہیں ہو گی۔';

  @override
  String get stop => 'بند کریں';

  @override
  String get flLiveTrackingActive => 'لائیو ٹریکنگ فعال ہے';

  @override
  String get flLiveReconnecting => 'لائیو فیڈ دوبارہ جڑ رہی ہے';

  @override
  String flOnlineOfTotal(Object p0, Object p1) {
    return '$p1 میں سے $p0 گاڑیاں آن لائن';
  }

  @override
  String get flBadgeLive => 'لائیو';

  @override
  String get flBadgeSync => 'سنک';

  @override
  String flCriticalAlertsNeedAttention(Object p0) {
    return '$p0 اہم الرٹس توجہ کے منتظر ہیں';
  }

  @override
  String get flSearchHint => 'پلیٹ، ڈرائیور یا کمپنی تلاش کریں…';

  @override
  String flVehiclesCount(Object p0) {
    return 'گاڑیاں · $p0';
  }

  @override
  String flVehiclesFiltered(Object p0, Object p1) {
    return 'گاڑیاں · $p1 میں سے $p0';
  }

  @override
  String flSortLabel(Object p0) {
    return 'ترتیب: $p0';
  }

  @override
  String get flSortTitle => 'گاڑیوں کی ترتیب';

  @override
  String get flSortName => 'نام';

  @override
  String get flTrackLive => 'لائیو ٹریک کریں';

  @override
  String get flDetails => 'تفصیل';

  @override
  String flNotReportingSince(Object p0) {
    return '$p0 سے رپورٹ نہیں ہو رہی';
  }

  @override
  String get flNoTrackerInstalled => 'GPS ٹریکر نصب نہیں';

  @override
  String get flAwaitingFirstFix => 'ٹریکر نصب ہے · پہلے GPS سگنل کا انتظار';

  @override
  String get flNoGps => 'GPS نہیں';

  @override
  String get flLastGps => 'آخری GPS';

  @override
  String get flDeviceBattery => 'ڈیوائس بیٹری';

  @override
  String get flTodayDistance => 'آج · فاصلہ';

  @override
  String get flStops => 'سٹاپس';

  @override
  String get flDriveTime => 'ڈرائیونگ ٹائم';

  @override
  String get flRouteHistory => 'روٹ ہسٹری';

  @override
  String get flNoDriverPhone => 'ڈرائیور کا فون نمبر نہیں';

  @override
  String get flVehicleDetails => 'گاڑی کی تفصیل';

  @override
  String get flRecenter => 'گاڑی پر واپس جائیں';

  @override
  String get flStale => 'پرانا ڈیٹا';

  @override
  String get flNotifications => 'اطلاعات';

  @override
  String flSynced(Object p0) {
    return 'سنک $p0';
  }

  @override
  String get flOfflineHint =>
      'لائیو پوزیشن نہیں — آخری معلوم مقام دکھایا جا رہا ہے';

  @override
  String get flNoPositionYet => 'اس گاڑی کی ابھی کوئی پوزیشن نہیں';

  @override
  String get flView => 'دیکھیں';

  @override
  String get ncTitle => 'نوٹیفکیشن سینٹر';

  @override
  String get ncToday => 'آج';

  @override
  String get ncEarlier => 'پہلے';

  @override
  String ncIgnition(Object p0) {
    return 'اگنیشن $p0';
  }

  @override
  String ncEventsGrouped(Object p0, Object p1) {
    return '$p0 ایونٹس اکٹھے · $p1';
  }

  @override
  String ncAlertsBanner(int p0) {
    String _temp0 = intl.Intl.pluralLogic(
      p0,
      locale: localeName,
      other: '$p0 الرٹس توجہ چاہتے ہیں',
      one: '1 الرٹ توجہ چاہتا ہے',
    );
    return '$_temp0';
  }

  @override
  String get ncAlertsBannerBody =>
      'انہیں الرٹس میں تسلیم کریں تاکہ ایسکلیشن رک جائے۔';

  @override
  String get ncViewAlerts => 'الرٹس دیکھیں';

  @override
  String get ncCritical => 'سنگین';

  @override
  String get ncWarning => 'انتباہ';

  @override
  String get ncNothingInFilter => 'اس فلٹر میں کچھ نہیں';

  @override
  String get onboardingSkip => 'چھوڑیں';

  @override
  String get otpCodeSent => 'تصدیقی کوڈ بھیج دیا گیا';

  @override
  String get otpTitle => 'تصدیقی کوڈ';

  @override
  String get otpEnterCodeSentTo =>
      'اس نمبر پر بھیجا گیا 6 ہندسوں کا کوڈ درج کریں';

  @override
  String get otpVerified => 'تصدیق ہو گئی';

  @override
  String get otpVerifyContinue => 'تصدیق کریں اور جاری رکھیں';

  @override
  String get otpNoCode => 'کوڈ نہیں ملا؟ ';

  @override
  String otpResendIn(int seconds) {
    return '$seconds سیکنڈ میں دوبارہ بھیجیں';
  }

  @override
  String get otpResendCode => 'کوڈ دوبارہ بھیجیں';

  @override
  String get otpEncrypted => 'اینڈ ٹو اینڈ انکرپٹڈ تصدیق';

  @override
  String get fuelNoReadings => 'ابھی تک ایندھن کی کوئی ریڈنگ نہیں۔';

  @override
  String get fuelNoRefills => 'ایندھن بھرنے کا کوئی واقعہ نہیں ملا۔';

  @override
  String get fuelCurrentLevel => 'موجودہ ایندھن کی سطح';

  @override
  String get fuelNoData => 'ایندھن کا کوئی ڈیٹا دستیاب نہیں۔';

  @override
  String get dashQuickFleetFilter => 'فلیٹ کا فوری فلٹر';

  @override
  String dashActivePercent(Object percent) {
    return '$percent% فعال';
  }

  @override
  String get earnWeekendBonusTitle => 'ویک اینڈ VIP شوفر بونس';

  @override
  String earnWeekendTripsOf(Object target) {
    return ' / $target ویک اینڈ ٹرپس';
  }

  @override
  String get payoutConfirmTitle => 'ادائیگی کی تصدیق کریں';

  @override
  String payoutConfirmBody(String amount, String bank, String iban) {
    return 'PKR $amount $bank میں منتقل کریں؟\nاکاؤنٹ: $iban\n\nپروسیسنگ فیس: PKR 0.00 (مفت)';
  }

  @override
  String get confirm => 'تصدیق کریں';

  @override
  String payoutDone(String amount, String bank) {
    return 'PKR $amount $bank میں منتقل ہو گئے';
  }

  @override
  String payoutFailed(String error) {
    return 'ادائیگی ناکام: $error';
  }

  @override
  String get payoutTitle => 'فوری ادائیگی';

  @override
  String get payoutRaastNetwork => 'SBP RAAST نیٹ ورک';

  @override
  String get payoutWalletTitle => 'فوری والٹ ادائیگی';

  @override
  String get payoutWalletBody =>
      'آپ کے رجسٹرڈ بینک اکاؤنٹ میں براہِ راست ادائیگی، لیجر فوراً کلیئر۔';

  @override
  String get payoutAvailable => 'فوری نکلوانے کے لیے دستیاب';

  @override
  String payoutDailyCap(String amount) {
    return 'روزانہ حد: PKR $amount';
  }

  @override
  String get payoutTransferAmount => 'منتقلی کی رقم';

  @override
  String get payoutTransferTo => 'منتقل کریں بنام';

  @override
  String get payoutManageBanks => 'بینک منظم کریں';

  @override
  String get payoutLedgerSummary => 'ادائیگی لیجر خلاصہ';

  @override
  String get payoutNetCredited => 'کل جمع شدہ رقم';

  @override
  String get payoutEscrowNote =>
      'کمرشل ٹرانسپورٹ ہدایت کے تحت SheikhGo فلیٹ ایسکرو کی ضمانت';

  @override
  String cargoSynced(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count آف لائن اپڈیٹس سنک ہو گئیں',
      one: '1 آف لائن اپڈیٹ سنک ہو گئی',
    );
    return '$_temp0';
  }

  @override
  String cargoSyncFailed(String error) {
    return 'آف لائن اپڈیٹس سنک نہیں ہو سکیں: $error';
  }

  @override
  String get cargoIssuesTitle => 'آف لائن اپڈیٹس جن پر توجہ درکار ہے';

  @override
  String cargoReadQueueFailed(String error) {
    return 'آف لائن اپڈیٹس پڑھی نہیں جا سکیں: $error';
  }

  @override
  String get cargoAppTitle => 'CargoClear ERP';

  @override
  String cargoPendingOffline(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count آف لائن اپڈیٹس زیرِ التوا',
      one: '1 آف لائن اپڈیٹ زیرِ التوا',
    );
    return '$_temp0';
  }

  @override
  String get cargoQueuedTapToSync => 'ڈیوائس پر محفوظ — سنک کے لیے ٹیپ کریں';

  @override
  String cargoNeedsAttention(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count آف لائن اپڈیٹس پر توجہ درکار ہے',
      one: '1 آف لائن اپڈیٹ پر توجہ درکار ہے',
    );
    return '$_temp0';
  }

  @override
  String get cargoQueueFailed => 'آف لائن قطار پر کارروائی نہیں ہو سکی';

  @override
  String get cargoNoShipments => 'کوئی شپمنٹ دستیاب نہیں۔';

  @override
  String get cargoDetailLoadFailed => 'شپمنٹ کی تفصیلات لوڈ نہیں ہو سکیں۔';

  @override
  String get cargoOrigin => 'روانگی';

  @override
  String cargoRouteSummary(
      String mode, String origin, String destination, String reference) {
    return '$mode · $origin → $destination\nحوالہ: $reference';
  }

  @override
  String get cargoUpdateStatusTitle => 'اسٹیٹس اپڈیٹ کریں (آف لائن بھی)';

  @override
  String get cargoSubmitUpdate => 'اپڈیٹ جمع کریں';

  @override
  String get cargoTrackingTimeline => 'ٹریکنگ ٹائم لائن';

  @override
  String get safetyTitle => 'حفاظت اور تھکاوٹ';

  @override
  String get safetyExecIndex => 'ایگزیکٹو سیفٹی انڈیکس';

  @override
  String safetyOverall(Object score) {
    return 'مجموعی کارکردگی $score';
  }

  @override
  String get safetyPartialData => 'اس مدت کے لیے ٹیلی میٹکس ڈیٹا نامکمل ہے۔';

  @override
  String get safetyNotOnShift =>
      'آپ شفٹ پر نہیں ہیں۔ ڈیوٹی کے گھنٹے ٹریک کرنے کے لیے حاضری سے کلاک اِن کریں۔';

  @override
  String get safetyHoursToday => 'آج شفٹ کے گھنٹے';

  @override
  String get safetyCameraTitle => 'کیمرا تھکاوٹ مانیٹر';

  @override
  String get safetyCameraBody =>
      'تجرباتی۔ پارکنگ یا ٹرپ کے دوران آنکھوں کے بند ہونے پر نظر رکھتا ہے اور ڈسپیچ کو چیک بھیجتا ہے۔';

  @override
  String get safetyDispatchWaiting =>
      'ڈسپیچ آپ کی تصدیق کا منتظر ہے۔ جواب دینے کے لیے ٹیپ کریں۔';

  @override
  String historyPdfFailed(String error) {
    return 'PDF نہیں بن سکی: $error';
  }

  @override
  String get historyShareTripLink => 'ٹرپ کا لنک شیئر کریں';

  @override
  String get historyTripReportPdfMenu => 'ٹرپ رپورٹ (PDF)';

  @override
  String get historyTripReportPdf => 'ٹرپ رپورٹ PDF';

  @override
  String playbackSpeedLimit(String kmh) {
    return 'حد $kmh';
  }

  @override
  String get gaQueuedSubmitted => 'آف لائن محفوظ چوری کی رپورٹیں جمع ہو گئیں۔';

  @override
  String get gaMarkedAuthorized =>
      'مجاز کے طور پر نشان زد۔ مزید کوئی کارروائی نہیں ہو گی۔';

  @override
  String get gaConfirmFailed => 'تصدیق نہیں ہو سکی۔ دوبارہ کوشش کریں۔';

  @override
  String get gaArmingFailed => 'گاڑی کی حفاظتی حالت اپڈیٹ نہیں ہو سکی۔';

  @override
  String gaEmergencyContactsTitle(String plate) {
    return 'ہنگامی رابطے · $plate';
  }

  @override
  String get gaNoContacts => 'ابھی تک کوئی ہنگامی رابطہ شامل نہیں کیا گیا۔';

  @override
  String get gaIncludeVoiceCall =>
      'خطرہ بڑھنے پر خودکار وائس کال بھی شامل کریں';

  @override
  String get gaAddContact => 'رابطہ شامل کریں';

  @override
  String get gaPrefsTitle => 'گارڈین الرٹ ترجیحات اور رضامندی';

  @override
  String get gaSmsAlerts => 'SMS الرٹس';

  @override
  String get gaWhatsAppAlerts => 'واٹس ایپ الرٹس';

  @override
  String get gaVoiceConsent => 'خودکار سیکیورٹی وائس کال کی رضامندی';

  @override
  String get gaVoiceConsentBody =>
      'سنگین الرٹس پر خودکار انٹرایکٹو وائس کالز وصول کرنے کے لیے ضروری ہے۔';

  @override
  String get gaPrefsSaved => 'گارڈین الرٹ ترجیحات محفوظ ہو گئیں۔';

  @override
  String get gaSavePrefs => 'ترجیحات محفوظ کریں';

  @override
  String get gaReportStolenTitle => 'گاڑی چوری کی رپورٹ کریں؟';

  @override
  String gaReportStolenBody(String plate) {
    return 'اس سے $plate کے لیے ہنگامی چوری کا واقعہ درج ہو گا۔ سیکیورٹی سینٹر اور آپ کے ہنگامی رابطوں کو اطلاع دی جائے گی۔\n\nپولیس سے رابطہ کریں۔ چوروں کا پیچھا کرنے یا انہیں خود روکنے کی کوشش نہ کریں۔';
  }

  @override
  String get gaReportStolen => 'چوری کی رپورٹ کریں';

  @override
  String gaTheftOpened(String plate) {
    return '$plate کے لیے چوری کا واقعہ درج ہو گیا۔';
  }

  @override
  String gaTheftQueuedOffline(String plate) {
    return 'نیٹ ورک نہیں: $plate کی چوری کی رپورٹ آف لائن محفوظ ہے اور خود بخود جمع ہو جائے گی۔';
  }

  @override
  String get gaTitle => 'گارڈین AI';

  @override
  String gaQueuedCount(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: 'چوری کی $count رپورٹیں آف لائن محفوظ',
      one: 'چوری کی 1 رپورٹ آف لائن محفوظ',
    );
    return '$_temp0';
  }

  @override
  String get gaPullToRetry => 'ابھی دوبارہ جمع کرنے کے لیے نیچے کھینچیں۔';

  @override
  String get gaNoActiveAlerts => 'کوئی فعال سیکیورٹی الرٹ نہیں۔';

  @override
  String gaAlertPlateRisk(String plate, Object score) {
    return '$plate · خطرہ $score/100';
  }

  @override
  String get gaThisWasMe => 'یہ میں تھا';

  @override
  String get gaContacts => 'رابطے';

  @override
  String get gaReportStolenButton => 'گاڑی چوری کی رپورٹ کریں';

  @override
  String get drvAvgScore => 'اوسط اسکور';

  @override
  String get drvNoScore => 'اسکور نہیں';

  @override
  String drvSuspendedAssigned(Object p0, Object p1) {
    return '$p0 معطل ہے مگر ابھی بھی $p1 پر لگا ہے';
  }

  @override
  String get drvReassignHint => 'گاڑی کسی فعال ڈرائیور کو دیں';

  @override
  String drvLicencesExpired(Object p0) {
    return '$p0 لائسنس ختم';
  }

  @override
  String drvLicencesExpiring(Object p0) {
    return '$p0 لائسنس جلد ختم';
  }

  @override
  String drvPendingVerification(Object p0) {
    return '$p0 تصدیق کے منتظر';
  }

  @override
  String drvTopDriver(Object p0) {
    return 'بہترین ڈرائیور: $p0';
  }

  @override
  String get drvNoVehicle => 'گاڑی نہیں';

  @override
  String get drvGpsOffline => 'GPS آف لائن';

  @override
  String get drvTotalDrivers => 'کل ڈرائیور';

  @override
  String get drvViolations => 'کھلی خلاف ورزیاں';

  @override
  String get alAcknowledged => 'تسلیم شدہ';

  @override
  String get ratingExcellent => 'بہترین';

  @override
  String get ratingFair => 'مناسب';

  @override
  String get ratingPoor => 'کمزور';

  @override
  String get drivingAnomalies => 'غیر معمولی ڈرائیونگ';

  @override
  String get anomalySpeedDrop => 'رفتار میں اچانک کمی';

  @override
  String get anomalyOffRoute => 'راستے سے ہٹ کر';

  @override
  String get anomalyNightArea => 'رات کو نئے علاقے میں ڈرائیونگ';

  @override
  String get anomalyOther => 'غیر معمولی ڈرائیونگ';

  @override
  String get anomaliesToReview => 'جائزہ باقی';

  @override
  String get markReviewed => 'جائزہ مکمل کریں';

  @override
  String get reviewed => 'جائزہ مکمل';

  @override
  String get noAnomalies => 'کوئی غیر معمولی ڈرائیونگ نہیں';

  @override
  String get noAnomaliesHint =>
      'رفتار میں اچانک کمی، راستے سے ہٹنا اور رات کے غیر معمولی سفر یہاں نظر آئیں گے۔';

  @override
  String get sosAlertsTitle => 'ایس او ایس الرٹس';

  @override
  String get sosNeedsHelp => 'مدد درکار';

  @override
  String get noOpenSos => 'کوئی کھلا ایس او ایس نہیں';

  @override
  String get noOpenSosHint =>
      'جب ڈرائیور ایس او ایس دبائے گا تو یہاں نظر آئے گا۔';

  @override
  String get noResolvedSos => 'ابھی کوئی حل شدہ ایس او ایس نہیں';

  @override
  String get sosFromTrackers => 'ٹریکر کا ایس او ایس بٹن';

  @override
  String sosResponder(Object p0) {
    return 'مدد کرنے والا: $p0';
  }

  @override
  String get sosNoLocation => 'مقام موصول نہیں ہوا';

  @override
  String get sosResolveConfirm =>
      'یہ ایس او ایس صرف تب حل کریں جب ڈرائیور محفوظ ہو۔';

  @override
  String get sosMarkedResolved => 'ایس او ایس حل ہو گیا';

  @override
  String get clientLinkTitle => 'گاہک کے لیے ٹریکنگ لنک';

  @override
  String get clientLinkHint =>
      'گاہک لاگ اِن کیے بغیر یہ سفر لائیو دیکھ سکتا ہے۔';

  @override
  String get clientLinkValidFor => 'مدت';

  @override
  String clientLinkHours(Object p0) {
    return '$p0 گھنٹے';
  }

  @override
  String get clientLinkCreate => 'لنک بنائیں';

  @override
  String get clientLinkCreateNew => 'نیا لنک بنائیں';

  @override
  String get clientLinkReplaces => 'نیا لنک بننے پر پرانا لنک بند ہو جائے گا۔';

  @override
  String get clientLinkCopy => 'کاپی کریں';

  @override
  String get clientLinkShare => 'شیئر کریں';

  @override
  String get clientLinkCopied => 'لنک کاپی ہو گیا';

  @override
  String get clientLinkStop => 'لنک بند کریں';

  @override
  String get clientLinkStopConfirm => 'گاہک یہ لنک دوبارہ نہیں کھول سکے گا۔';

  @override
  String get clientLinkStopped => 'لنک بند ہو گیا';

  @override
  String get clientLinkCannotShow =>
      'یہ لنک دوبارہ نہیں دکھایا جا سکتا۔ نیا لنک بنائیں۔';

  @override
  String clientLinkShareText(Object p0) {
    return 'اپنا سفر لائیو دیکھیں: $p0';
  }

  @override
  String get mediaAccessOff =>
      'اس ایپ کے لیے کیمرا یا تصاویر کی اجازت بند ہے۔ سیٹنگز میں جا کر کھولیں۔';

  @override
  String get receiptPhoto => 'رسید کی تصویر';

  @override
  String get cannotLoadImage => 'تصویر لوڈ نہیں ہو سکی';

  @override
  String get couldNotOpenMaps => 'نقشہ نہیں کھل سکا';
}
