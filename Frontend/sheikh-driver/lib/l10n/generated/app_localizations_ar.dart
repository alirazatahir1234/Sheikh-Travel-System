// ignore: unused_import
import 'package:intl/intl.dart' as intl;
import 'app_localizations.dart';

// ignore_for_file: type=lint

/// The translations for Arabic (`ar`).
class AppLocalizationsAr extends AppLocalizations {
  AppLocalizationsAr([String locale = 'ar']) : super(locale);

  @override
  String get appTitle => 'شيخ جو للتتبع';

  @override
  String get pageNotFoundTitle => 'الصفحة غير موجودة';

  @override
  String get pageNotFoundBody => 'هذه الصفحة غير موجودة أو لم تعد متاحة.';

  @override
  String get goToDashboard => 'الذهاب إلى لوحة التحكم';

  @override
  String get owHome => 'الرئيسية';

  @override
  String get owMenu => 'القائمة';

  @override
  String owSeeAll(String count) {
    return 'عرض الكل $count';
  }

  @override
  String owNeedsYou(int count, String label) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$label أمرًا يحتاجك',
      many: '$label أمرًا يحتاجك',
      few: '$label أمور تحتاجك',
      two: 'أمران يحتاجانك',
      one: 'أمر واحد يحتاجك',
    );
    return '$_temp0';
  }

  @override
  String get owChooseCompany => 'اختر شركة لترى ما يحتاجك';

  @override
  String owCouldNotCheck(String what) {
    return 'تعذر التحقق من: $what';
  }

  @override
  String get owSourceSos => 'نداء الطوارئ';

  @override
  String get owSourceAlerts => 'التنبيهات';

  @override
  String get owSourceSecurity => 'الأمان';

  @override
  String get owSourceVehicles => 'المركبات';

  @override
  String get owSourceService => 'الصيانة';

  @override
  String get owSourcePapers => 'الأوراق';

  @override
  String get owAskAi => 'اسأل الذكاء الاصطناعي';

  @override
  String get owMoving => 'تتحرك';

  @override
  String get owParked => 'متوقفة';

  @override
  String get owNoSignal => 'لا إشارة';

  @override
  String get owAll => 'الكل';

  @override
  String get owNoTracker => 'لا يوجد جهاز تتبع';

  @override
  String get owNeverSent => 'لم ترسل إشارة أبدًا';

  @override
  String get owJustNow => 'الآن';

  @override
  String get owEngineOnStanding => 'المحرك يعمل، متوقفة';

  @override
  String get owPressedSosState => 'ضغط زر الطوارئ';

  @override
  String get owPlateOrDriver => 'اللوحة أو السائق';

  @override
  String get owMap => 'الخريطة';

  @override
  String get owFindVehicle => 'ابحث عن مركبة';

  @override
  String get owNoVehicleHere => 'لا توجد مركبة هنا.';

  @override
  String get owNoDriver => 'بلا سائق';

  @override
  String get owFilters => 'عوامل التصفية';

  @override
  String get owOpen => 'فتح';

  @override
  String get owFollowLive => 'تابع مباشرة';

  @override
  String get owPastTrips => 'الرحلات السابقة';

  @override
  String get owMoreDetails => 'مزيد من التفاصيل';

  @override
  String get owDriver => 'السائق';

  @override
  String get owEngine => 'المحرك';

  @override
  String get owOn => 'يعمل';

  @override
  String get owOff => 'مطفأ';

  @override
  String get owNotReported => 'غير معروف';

  @override
  String owLastKnown(String value) {
    return '$value، آخر معلومة';
  }

  @override
  String get owTrackerBattery => 'بطارية جهاز التتبع';

  @override
  String get owNextService => 'الصيانة التالية';

  @override
  String get owNotSet => 'غير محدد';

  @override
  String get owPapers => 'الأوراق';

  @override
  String owPaperEnded(String name) {
    return 'انتهت صلاحية $name';
  }

  @override
  String get owPapersInDate => 'كلها سارية';

  @override
  String get owLockStopEngine => 'القفل وإيقاف المحرك';

  @override
  String get owToDo => 'المطلوب';

  @override
  String get owDone => 'تم';

  @override
  String get owSosButton => 'ضُغط زر الطوارئ';

  @override
  String get owPowerCut => 'انقطعت طاقة جهاز التتبع';

  @override
  String get owTow => 'المركبة تُسحب';

  @override
  String get owUrgentAlert => 'تنبيه عاجل';

  @override
  String get owPossibleTheft => 'احتمال سرقة';

  @override
  String owNoSignalFor(String time) {
    return 'لا إشارة منذ $time';
  }

  @override
  String owVehiclesNoSignal(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count مركبة بلا إشارة',
      many: '$count مركبة بلا إشارة',
      few: '$count مركبات بلا إشارة',
      two: 'مركبتان بلا إشارة',
      one: 'مركبة واحدة بلا إشارة',
    );
    return '$_temp0';
  }

  @override
  String get owTooFastPlain => 'سرعة زائدة';

  @override
  String get owHardBraking => 'فرملة قوية';

  @override
  String get owHardAcceleration => 'تسارع قوي';

  @override
  String get owLeftZonePlain => 'غادرت المنطقة';

  @override
  String get owZoneAlert => 'تنبيه منطقة';

  @override
  String get owLowBattery => 'بطارية جهاز التتبع منخفضة';

  @override
  String get owVehicleAlert => 'تنبيه مركبة';

  @override
  String get owServiceLate => 'الصيانة متأخرة';

  @override
  String owServicesLate(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count صيانة متأخرة',
      many: '$count صيانة متأخرة',
      few: '$count صيانات متأخرة',
      two: 'صيانتان متأخرتان',
      one: 'صيانة واحدة متأخرة',
    );
    return '$_temp0';
  }

  @override
  String owPapersEnded(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count ورقة منتهية',
      many: '$count ورقة منتهية',
      few: '$count أوراق منتهية',
      two: 'ورقتان منتهيتان',
      one: 'ورقة واحدة منتهية',
    );
    return '$_temp0';
  }

  @override
  String owPapersEndSoon(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count ورقة تنتهي قريبًا',
      many: '$count ورقة تنتهي قريبًا',
      few: '$count أوراق تنتهي قريبًا',
      two: 'ورقتان تنتهيان قريبًا',
      one: 'ورقة واحدة تنتهي قريبًا',
    );
    return '$_temp0';
  }

  @override
  String get owToday => 'اليوم';

  @override
  String owCallName(String name) {
    return 'اتصل بـ $name';
  }

  @override
  String get owCallDriver => 'اتصل بالسائق';

  @override
  String get owCall => 'اتصال';

  @override
  String get owSeeOnMap => 'عرض على الخريطة';

  @override
  String get owSeeList => 'عرض القائمة';

  @override
  String get owSeeService => 'عرض الصيانة';

  @override
  String get owSeePapers => 'عرض الأوراق';

  @override
  String get owSeeVehicle => 'عرض المركبة';

  @override
  String get owSeeTimes => 'عرض الأوقات';

  @override
  String get owOpenSecurity => 'فتح الأمان';

  @override
  String get owMarkedDone => 'تم وضع علامة منجز';

  @override
  String get owCouldNotSave => 'تعذر الحفظ. حاول مجددًا.';

  @override
  String get owSosOverQuestion => 'هل انتهى نداء الطوارئ؟';

  @override
  String get owSortedQuestion => 'هل حُلّت المشكلة؟';

  @override
  String get owMovesToDone => 'سينتقل إلى تم لجميع من في شركتك.';

  @override
  String get owYesDone => 'نعم، تم';

  @override
  String get owNotYet => 'ليس بعد';

  @override
  String get owNothingToDo => 'لا شيء مطلوب';

  @override
  String get owNothingHereYet => 'لا شيء هنا بعد';

  @override
  String get owClosesItself => 'يُغلق تلقائيًا عند عودة الإشارة';

  @override
  String get owAllSosCalls => 'كل نداءات الطوارئ';

  @override
  String get owDrivingEvents => 'أحداث القيادة';

  @override
  String owShowingOnly(String name) {
    return 'عرض $name فقط';
  }

  @override
  String get owShowAll => 'عرض الكل';

  @override
  String get owOnTrip => 'في رحلة';

  @override
  String get owOnDuty => 'في الخدمة';

  @override
  String get owOffDuty => 'خارج الخدمة';

  @override
  String get owOnLeave => 'في إجازة';

  @override
  String get owSuspended => 'موقوف';

  @override
  String get owNotActive => 'غير نشط';

  @override
  String get owNoVehicle => 'بلا مركبة';

  @override
  String get owAdd => 'إضافة';

  @override
  String get owNameOrPlate => 'الاسم أو اللوحة';

  @override
  String get owLicenceEnded => 'انتهت صلاحية الرخصة';

  @override
  String get owLicenceEndsSoon => 'الرخصة تنتهي قريبًا';

  @override
  String owSuspendedHasVehicle(String plate) {
    return 'موقوف لكن لديه $plate';
  }

  @override
  String get owNotVerified => 'لم يتم التحقق بعد';

  @override
  String get owNoDriversYet => 'لا يوجد سائقون بعد';

  @override
  String get owNoDriverHere => 'لا يوجد سائق هنا.';

  @override
  String get owSosCheckFailed => 'تعذر التحقق من الطوارئ';

  @override
  String get owSafetyScore => 'درجة السلامة';

  @override
  String get owNoPhone => 'لا يوجد رقم هاتف';

  @override
  String get owCouldNotCall => 'تعذر فتح تطبيق الهاتف';

  @override
  String get owWork => 'العمل';

  @override
  String get owMoneyPapers => 'المال والأوراق';

  @override
  String get owYou => 'أنت';

  @override
  String get owTripsBookings => 'الرحلات والحجوزات';

  @override
  String get owWhoDrivesWhat => 'من يقود ماذا';

  @override
  String get owServiceRepair => 'الصيانة والإصلاح';

  @override
  String get owZonesParking => 'المناطق والمواقف';

  @override
  String get owLockTheft => 'القفل والسرقة';

  @override
  String get owFuel => 'الوقود';

  @override
  String get owEarningsPay => 'الأرباح وأجور السائقين';

  @override
  String get owReports => 'التقارير';

  @override
  String get owNotifications => 'الإشعارات';

  @override
  String get owProfileSettings => 'الملف والإعدادات';

  @override
  String get owHelp => 'المساعدة';

  @override
  String get owRecentActivity => 'النشاط الأخير';

  @override
  String get owCouldNotLoad => 'تعذر التحميل';

  @override
  String get owTryAgain => 'حاول مجددًا';

  @override
  String get owBack => 'رجوع';

  @override
  String get owClear => 'مسح';

  @override
  String get owClose => 'إغلاق';

  @override
  String owToDoCount(String count) {
    return '$count مطلوب';
  }

  @override
  String get owVehicleGone => 'هذه المركبة ليست في قائمتك';

  @override
  String get owDueToday => 'مستحقة اليوم';

  @override
  String get owTamper => 'تم العبث بجهاز التتبع';

  @override
  String get owNotArrived => 'لم تصل في الموعد';

  @override
  String get owStayedTooLong => 'بقيت مدة طويلة';

  @override
  String get owEngineOnInZone => 'المحرك يعمل وهي متوقفة';

  @override
  String owMovingAgo(String time) {
    return 'كانت تتحرك، $time';
  }

  @override
  String get owVehicleName => 'مركبة';

  @override
  String get owFollowNeedsTracker =>
      'للمتابعة المباشرة تحتاج هذه المركبة إلى جهاز تتبع';

  @override
  String get owFollowNeedsSignal =>
      'يمكنك متابعتها مباشرة عندما يرسل جهاز التتبع إشارة';

  @override
  String get owNotAllChecked => 'تعذر التحقق من كل شيء';

  @override
  String get owPickCompany => 'اختر الشركة';

  @override
  String get owAllCompanies => 'كل الشركات';

  @override
  String get owVehiclesNotLoaded => 'تعذر تحميل المركبات';

  @override
  String get owNoVehiclesYet => 'لا توجد مركبات بعد';

  @override
  String get owMapOfVehicles => 'خريطة مركباتك';

  @override
  String get owSearchAll => 'ابحث عن مركبة أو سائق أو رحلة';

  @override
  String get owBookings => 'الحجوزات';

  @override
  String get owZones => 'المناطق';

  @override
  String get owParking => 'المواقف';

  @override
  String get owTheftProtection => 'الحماية من السرقة';

  @override
  String get owAlertsByKind => 'التنبيهات حسب النوع';

  @override
  String get owEarnings => 'الأرباح';

  @override
  String get owDriverPay => 'أجور السائقين';

  @override
  String get owAllReports => 'كل التقارير';

  @override
  String get owKmDriven => 'الكيلومترات المقطوعة';

  @override
  String get owProfile => 'الملف الشخصي';

  @override
  String get owSettings => 'الإعدادات';

  @override
  String get owSettingsSub => 'اللغة، الوضع الداكن، تسجيل الخروج';

  @override
  String get owAlerts => 'التنبيهات';

  @override
  String get owMoreAlerts => 'توجد تنبيهات أخرى غير هذه';

  @override
  String get owChoose => 'اختر';

  @override
  String get owShowingSome => 'عرض بعض التنبيهات فقط';

  @override
  String get owTypeTow => 'سحب المركبة';

  @override
  String get owTypePowerCut => 'انقطاع الطاقة';

  @override
  String get owTypeLowBattery => 'البطارية المنخفضة';

  @override
  String get owAlsoToday => 'حدث اليوم أيضًا';

  @override
  String get owLicenceEndedOrSoon => 'رخصة منتهية أو تنتهي قريبًا';

  @override
  String get owChooseCompanyDrivers => 'اختر شركة لترى سائقيها';

  @override
  String get owChooseCompanyButton => 'اختر الشركة';

  @override
  String get owVehicles => 'المركبات';

  @override
  String get owTrackerSignal => 'إشارة جهاز التتبع';

  @override
  String get owGood => 'جيدة';

  @override
  String get owWeak => 'ضعيفة';

  @override
  String get owHasDriver => 'لها سائق';

  @override
  String get owHasAlert => 'عليها تنبيه';

  @override
  String get owNoAlert => 'بلا تنبيه';

  @override
  String get owNotOnMap => 'ليست على الخريطة، موقعها غير معروف';

  @override
  String owMoreTypePlate(int count) {
    return '$count أخرى. اكتب اللوحة أو اسم السائق.';
  }

  @override
  String get owSearch => 'بحث';

  @override
  String owSecondsAgo(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: 'قبل $count ثانية',
      many: 'قبل $count ثانية',
      few: 'قبل $count ثوانٍ',
      two: 'قبل ثانيتين',
      one: 'قبل ثانية',
    );
    return '$_temp0';
  }

  @override
  String owMinutesAgo(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: 'قبل $count دقيقة',
      many: 'قبل $count دقيقة',
      few: 'قبل $count دقائق',
      two: 'قبل دقيقتين',
      one: 'قبل دقيقة',
    );
    return '$_temp0';
  }

  @override
  String owHoursAgo(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: 'قبل $count ساعة',
      many: 'قبل $count ساعة',
      few: 'قبل $count ساعات',
      two: 'قبل ساعتين',
      one: 'قبل ساعة',
    );
    return '$_temp0';
  }

  @override
  String owDaysAgo(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: 'قبل $count يومًا',
      many: 'قبل $count يومًا',
      few: 'قبل $count أيام',
      two: 'قبل يومين',
      one: 'قبل يوم',
    );
    return '$_temp0';
  }

  @override
  String owSpanMinutes(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count دقيقة',
      many: '$count دقيقة',
      few: '$count دقائق',
      two: 'دقيقتين',
      one: 'دقيقة واحدة',
    );
    return '$_temp0';
  }

  @override
  String owSpanHours(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count ساعة',
      many: '$count ساعة',
      few: '$count ساعات',
      two: 'ساعتين',
      one: 'ساعة واحدة',
    );
    return '$_temp0';
  }

  @override
  String owSpanDays(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count يومًا',
      many: '$count يومًا',
      few: '$count أيام',
      two: 'يومين',
      one: 'يوم واحد',
    );
    return '$_temp0';
  }

  @override
  String owSpeed(String speed) {
    return '$speed كم/⁠س';
  }

  @override
  String owInKm(String km) {
    return 'بعد $km كم';
  }

  @override
  String owLateByKm(String km) {
    return 'متأخرة $km كم';
  }

  @override
  String owInDays(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: 'خلال $count يومًا',
      many: 'خلال $count يومًا',
      few: 'خلال $count أيام',
      two: 'خلال يومين',
      one: 'خلال يوم',
    );
    return '$_temp0';
  }

  @override
  String owDaysLate(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: 'متأخرة $count يومًا',
      many: 'متأخرة $count يومًا',
      few: 'متأخرة $count أيام',
      two: 'متأخرة يومين',
      one: 'متأخرة يومًا',
    );
    return '$_temp0';
  }

  @override
  String owTooFast(String speed) {
    return 'سرعة زائدة: $speed كم/⁠س';
  }

  @override
  String owLimit(String speed) {
    return 'الحد $speed';
  }

  @override
  String owTitleTimes(int count, String title) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$title، $count مرة',
      many: '$title، $count مرة',
      few: '$title، $count مرات',
      two: '$title، مرتين',
      one: '$title',
    );
    return '$_temp0';
  }

  @override
  String owPaperEndsIn(int count, String name) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$name ينتهي خلال $count يومًا',
      few: '$name ينتهي خلال $count أيام',
      two: '$name ينتهي خلال يومين',
      one: '$name ينتهي خلال يوم',
      zero: '$name ينتهي اليوم',
    );
    return '$_temp0';
  }

  @override
  String owEngineTimes(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: 'المحرك عمل وتوقف $count مرة',
      many: 'المحرك عمل وتوقف $count مرة',
      few: 'المحرك عمل وتوقف $count مرات',
      two: 'المحرك عمل وتوقف مرتين',
      one: 'المحرك عمل أو توقف مرة',
    );
    return '$_temp0';
  }

  @override
  String get owNeverReported => 'بدون جهاز تتبع، أو لم يرسل شيئًا بعد';

  @override
  String get owAllWell => 'لا شيء يحتاج إليك الآن';

  @override
  String get owTypeTrackerAlarm => 'إنذار من جهاز التتبع';

  @override
  String get owTypeFuel => 'ربما سُحب وقود';

  @override
  String get owTypeEngineFault => 'عطل في المحرك';

  @override
  String get owTypeIdling => 'المحرك يعمل والمركبة واقفة طويلًا';

  @override
  String get owTypeService => 'حان موعد الصيانة';

  @override
  String get owUndo => 'تراجع';

  @override
  String owNoSignalSince(String time) {
    return 'لا إشارة منذ $time';
  }

  @override
  String get owList => 'قائمة المركبات';

  @override
  String owLeftZone(String zone) {
    return 'غادرت $zone';
  }

  @override
  String owPressedSos(String name) {
    return '$name ضغط زر الطوارئ';
  }

  @override
  String owLastSeenAt(String place) {
    return 'آخر ظهور في $place';
  }

  @override
  String get statusStarted => 'Started';

  @override
  String get statusCancelled => 'Cancelled';

  @override
  String get statusEnRoute => 'En route';

  @override
  String get statusPendingApproval => 'Pending approval';

  @override
  String get statusRejected => 'Rejected';

  @override
  String get statusConverted => 'Converted';

  @override
  String get statusDraft => 'Draft';

  @override
  String get statusInProgress => 'In progress';

  @override
  String get statusWaitingForParts => 'Waiting for parts';

  @override
  String get statusClosed => 'Closed';

  @override
  String get statusCorrective => 'Corrective';

  @override
  String get statusPreventive => 'Preventive';

  @override
  String get statusLow => 'Low';

  @override
  String get statusMedium => 'Medium';

  @override
  String get statusHigh => 'High';

  @override
  String get statusTransmission => 'Transmission';

  @override
  String get statusBrake => 'Brake';

  @override
  String get statusTire => 'Tire';

  @override
  String get statusElectrical => 'Electrical';

  @override
  String get statusAc => 'AC';

  @override
  String get statusBodyDamage => 'Body damage';

  @override
  String get statusOilChange => 'Oil change';

  @override
  String get statusOther => 'Other';

  @override
  String get statusPetrol => 'Petrol';

  @override
  String get statusDiesel => 'Diesel';

  @override
  String get statusCng => 'CNG';

  @override
  String get statusGeneral => 'General';

  @override
  String get statusDepot => 'Depot';

  @override
  String get statusCustomerSite => 'Customer site';

  @override
  String get statusAccepted => 'Accepted';

  @override
  String get statusArrived => 'Arrived';

  @override
  String get statusOnboard => 'Onboard';

  @override
  String get ownerTracking => 'Owner tracking';

  @override
  String get fleetOperations => 'Fleet operations';

  @override
  String get sessionExpired2 => 'Session Expired';

  @override
  String get accessRestricted => 'Access Restricted';

  @override
  String get workOrders => 'Work orders';

  @override
  String get user => 'User';

  @override
  String get allShapes => 'All shapes';

  @override
  String get anyStatus => 'Any status';

  @override
  String get noVehiclesFound2 => 'No Vehicles Found';

  @override
  String get accessRestricted2 => 'Access restricted';

  @override
  String get liveTracking => 'Live tracking';

  @override
  String get open => 'Open';

  @override
  String get event => 'Event';

  @override
  String get area => 'Area';

  @override
  String get heading => 'Heading';

  @override
  String get resolving => 'Resolving…';

  @override
  String get pleaseTryAgain => 'Please try again.';

  @override
  String get critical2 => 'Critical';

  @override
  String get warning2 => 'Warning';

  @override
  String get info2 => 'Info';

  @override
  String get upcoming => 'Upcoming';

  @override
  String get inProgress => 'In Progress';

  @override
  String get wos => 'WOs';

  @override
  String get expiredDocs => 'Expired docs';

  @override
  String get due7d => 'Due 7d';

  @override
  String get goodMorning => 'Good Morning';

  @override
  String get goodAfternoon => 'Good Afternoon';

  @override
  String get goodEvening => 'Good Evening';

  @override
  String get vehicle2 => 'Vehicle: ';

  @override
  String get tow => 'Tow';

  @override
  String get powerCut => 'Power cut';

  @override
  String get lowBattery => 'Low battery';

  @override
  String get consumed => 'Consumed';

  @override
  String get dashboard => 'Dashboard';

  @override
  String get stopDuration => 'Stop duration';

  @override
  String get accuracy => 'Accuracy';

  @override
  String get geofence2 => 'Geofence';

  @override
  String get parked => 'Parked';

  @override
  String get good => 'Good';

  @override
  String get weak => 'Weak';

  @override
  String get withAlerts => 'With alerts';

  @override
  String get noAlerts2 => 'No alerts';

  @override
  String get last6h => 'Last 6h';

  @override
  String get custom => 'Custom';

  @override
  String get monitoringPrototype => 'Monitoring (prototype)';

  @override
  String cameraUnavailable(Object p0) {
    return 'Camera unavailable: $p0';
  }

  @override
  String get licenseExpired => 'License expired';

  @override
  String get licenseExpiring => 'License expiring';

  @override
  String get searchNameOrPhone => 'Search name or phone…';

  @override
  String get searchNamePlateOrDriver => 'Search name, plate, or driver…';

  @override
  String driver4(Object p0) {
    return 'Driver #$p0';
  }

  @override
  String get newCheck => 'New check';

  @override
  String company3(Object p0) {
    return 'الشركة رقم $p0';
  }

  @override
  String get needsAttention => 'Needs attention';

  @override
  String get activeNow => 'Active now';

  @override
  String get mfaRequired => 'MFA required';

  @override
  String get passwordExpired => 'Password expired';

  @override
  String get assignedVehicle => 'Assigned vehicle';

  @override
  String get weekly => 'Weekly';

  @override
  String get monthly => 'Monthly';

  @override
  String get yearly => 'Yearly';

  @override
  String get rectangle => 'Rectangle';

  @override
  String get outsideStale => 'Outside · stale';

  @override
  String get cost => 'Cost';

  @override
  String get refills => 'Refills';

  @override
  String get efficiency2 => 'Efficiency';

  @override
  String get lastSeen2 => 'Last seen';

  @override
  String get battery => 'Battery';

  @override
  String get gsmSignal => 'GSM signal';

  @override
  String get odometer => 'Odometer';

  @override
  String get serviceSchedule => 'Service schedule';

  @override
  String get fromDate => 'From date';

  @override
  String get fromTime => 'From time';

  @override
  String get toDate => 'To date';

  @override
  String get toTime => 'To time';

  @override
  String get avgSpeed => 'Avg speed';

  @override
  String get maxSpeed => 'Max speed';

  @override
  String get engine => 'Engine';

  @override
  String get overspeed => 'Overspeed';

  @override
  String get harshBrake => 'Harsh brake';

  @override
  String get harshAccel => 'Harsh accel';

  @override
  String get end => 'End';

  @override
  String get from2 => 'From';

  @override
  String get to2 => 'To';

  @override
  String get time => 'Time';

  @override
  String get currentSpeed => 'Current speed';

  @override
  String get playRate => 'Play rate';

  @override
  String maxKmH2(Object p0) {
    return 'Max $p0 km/h';
  }

  @override
  String get addressUnavailable => 'Address unavailable';

  @override
  String get navigateStillWorksFromAddress =>
      'Navigate still works from the address.';

  @override
  String get moreThan99UnreadNotifications =>
      'More than 99 unread notifications';

  @override
  String get couldNotCompleteRequestPleaseCheck =>
      'Could not complete the request. Please check your connection and try again.';

  @override
  String get granted => 'Granted';

  @override
  String get denied => 'Denied';

  @override
  String get blocked => 'Blocked';

  @override
  String get restricted => 'Restricted';

  @override
  String get limited => 'Limited';

  @override
  String get company2 => 'Company';

  @override
  String get whyIsMyLocationShared => 'Why is my location shared?';

  @override
  String get gpsPointsAreSharedWithYour =>
      'GPS points are shared with your organization for operations and safety while you are on duty or on an active trip. You can review tracking status under Location & GPS in Settings.';

  @override
  String get whatHappensWhenIAmOffline => 'What happens when I am offline?';

  @override
  String get attendanceFuelTripsInspectionsAndDocuments =>
      'Attendance, fuel, trips, inspections, and documents can be queued offline and sync when you reconnect. Failed items appear under Offline Sync with retry options.';

  @override
  String get howDoITurnNotificationsOn =>
      'How do I turn notifications on or off?';

  @override
  String get useQuickSettingsNotificationsOrAlerts =>
      'Use Quick Settings → Notifications (or Alerts) on the Settings screen. System permission may still be required on your device.';

  @override
  String get whoDoIContactForAccount => 'Who do I contact for account access?';

  @override
  String get contactYourFleetAdministratorForCredentials =>
      'Contact your fleet administrator for credentials, corrections, or access requests. Use Contact Support for product or app issues when email is configured.';

  @override
  String get initializing => 'Initializing…';

  @override
  String get cameraPrototypeRunsOnIosAndroid =>
      'Camera prototype runs on iOS/Android builds.';

  @override
  String get couldnTLoadAlerts => 'Couldn\'t Load Alerts';

  @override
  String get weCouldnTFetchLatestAlerts =>
      'We couldn\'t fetch the latest alerts. Please check your internet connection and try again.';

  @override
  String get syncedJustNow => 'Synced just now';

  @override
  String completedInProgress(Object p0, Object p1) {
    return '$p0 Completed · $p1 In Progress';
  }

  @override
  String get noFuelLoggedToday => 'No fuel logged today';

  @override
  String dueOverdue(Object p0, Object p1) {
    return '$p0 Due · $p1 Overdue';
  }

  @override
  String get noVehicleAssigned => 'No vehicle assigned';

  @override
  String get manageVehicles => 'Manage vehicles';

  @override
  String get allTrips => 'All trips';

  @override
  String get allDrivers => 'All drivers';

  @override
  String get fuelLogs => 'Fuel logs';

  @override
  String get maint => 'Maint.';

  @override
  String get readyToAssign => 'Ready to assign';

  @override
  String get viewAll4 => 'View all →';

  @override
  String passwordExpiresInD(Object p0) {
    return 'Password expires in ${p0}d';
  }

  @override
  String get whatIsMyFleetStatus => 'What is my fleet status?';

  @override
  String get estimatedSettlementsAllocatedByTripGross =>
      'Estimated (settlements allocated by trip gross)';

  @override
  String circleMRadius(Object p0) {
    return 'Circle · $p0 m radius';
  }

  @override
  String get noVehicleStateYetAppearsAfter =>
      'No vehicle state yet — appears after the next position.';

  @override
  String get notAssignedToAnyVehicleBranch =>
      'Not assigned to any vehicle, branch, or department.';

  @override
  String get noEnterExitEventsInLast =>
      'No enter/exit events in the last 7 days.';

  @override
  String get tapMapToPlaceCentre => 'Tap the map to place the centre.';

  @override
  String get dragPinToMoveSliderSets =>
      'Drag the pin to move · slider sets radius.';

  @override
  String tapToAddPoints3Minimum(Object p0) {
    return 'Tap to add points ($p0/3 minimum).';
  }

  @override
  String shapeClosedPointsDragPointsTo(Object p0) {
    return 'Shape closed · $p0 points. Drag points to adjust.';
  }

  @override
  String get tapOppositeCorner => 'Tap the opposite corner.';

  @override
  String get tapOneCornerThenOppositeCorner =>
      'Tap one corner, then the opposite corner.';

  @override
  String get dragCornerToResize => 'Drag a corner to resize.';

  @override
  String get showAllVehiclesOfflineMoreThan =>
      'Show all vehicles offline more than 15 minutes';

  @override
  String get showOverspeedVehiclesRightNow =>
      'Show overspeed vehicles right now';

  @override
  String get summarizeTodaySGpsAlerts => 'Summarize today\'s GPS alerts';

  @override
  String get whichVehiclesHaveLowBattery => 'Which vehicles have low battery?';

  @override
  String get listGeofenceViolationsToday => 'List geofence violations today';

  @override
  String circleM(Object p0) {
    return 'Circle · $p0 m';
  }

  @override
  String get imeiUniqueId => 'IMEI / Unique ID';

  @override
  String get expiryDateOptional => 'Expiry date (optional)';

  @override
  String get tryClearingSearchOrFilters => 'Try clearing search or filters.';

  @override
  String get n0VehiclesVehiclesForThisTenant =>
      '0 vehicles — vehicles for this tenant will appear here once added.';

  @override
  String get sessionExpiredPleaseSignInAgain2 =>
      'Session expired — please sign in again.';

  @override
  String get accessRestrictedYourAccountRoleOr =>
      'Access restricted — your account role or tenant plan does not include this permission. Try signing out and back in if permissions were recently updated.';

  @override
  String get couldNotLoadVehicles => 'Could not load vehicles';

  @override
  String get noLiveVehicles => 'No live vehicles';

  @override
  String get noVehiclesCurrentlyReporting => 'No vehicles currently reporting';

  @override
  String get fleetDataNotLoadedYet => 'Fleet data not loaded yet';

  @override
  String fleetDataUpdated(Object p0) {
    return 'Fleet data updated $p0';
  }

  @override
  String get vehicleCannotBeAssigned => 'Vehicle cannot be assigned.';

  @override
  String get avgMax => 'Avg / Max';

  @override
  String get distanceSoFar => 'Distance so far';

  @override
  String get unknown => 'Unknown';

  @override
  String get positionAvailable => 'Position available';

  @override
  String sosCouldNotReachServerCall(Object p0) {
    return 'SOS could not reach the server: $p0 Call for help directly below.';
  }

  @override
  String get thisTripHasNoPickupOr =>
      'This trip has no pickup or drop-off coordinates.';

  @override
  String get somethingWentWrong => 'Something went wrong';

  @override
  String get search => 'Search…';

  @override
  String get noActiveFleetAlertsAtMoment =>
      'No active fleet alerts at the moment.';

  @override
  String get resolvedFleetAlertsWillAppearHere =>
      'Resolved fleet alerts will appear here.';

  @override
  String thereAreNoActiveAlertsFor(Object p0) {
    return 'There are no active $p0 alerts for your fleet right now.';
  }

  @override
  String get thereAreNoAlertsMatchingYour =>
      'There are no alerts matching your selected filters.';

  @override
  String get resolutionNotes2 => 'Resolution notes…';

  @override
  String get tripInfo => 'Trip info';

  @override
  String route2(Object p0) {
    return 'Route #$p0';
  }

  @override
  String get passengers => 'Passengers';

  @override
  String get amount => 'Amount';

  @override
  String get dispatch => 'Dispatch';

  @override
  String get unassigned => 'Unassigned';

  @override
  String get queue => 'Queue';

  @override
  String get confirmed => 'Confirmed';

  @override
  String get selectVehicleForThisDriver => 'Select a vehicle for this driver';

  @override
  String get selectVehicleForThisBooking => 'Select a vehicle for this booking';

  @override
  String get selectVehicleForThisTrip => 'Select a vehicle for this trip';

  @override
  String get selectDriver => 'Select a driver';

  @override
  String get selectDriverForThisBooking => 'Select a driver for this booking';

  @override
  String get selectDriverForThisTrip => 'Select a driver for this trip';

  @override
  String get selectDriverForThisVehicle => 'Select a driver for this vehicle';

  @override
  String serverUnavailableCheckYourConnection(Object p0) {
    return 'Server unavailable — check your connection. ($p0)';
  }

  @override
  String couldNotLoadPullToRefresh(Object p0, Object p1) {
    return 'Could not load $p0: $p1. Pull to refresh.';
  }

  @override
  String someSectionsCouldNotLoadPull(Object p0) {
    return 'Some sections could not load: $p0. Pull to refresh.';
  }

  @override
  String get todayAtGlance => 'Today at a glance';

  @override
  String get liveFleet => 'Live fleet';

  @override
  String get vehiclesNeedingAttention => 'Vehicles Needing Attention';

  @override
  String get neverSeen => 'Never Seen';

  @override
  String get fleetHealth => 'Fleet Health';

  @override
  String get todaySKpis => 'Today\'s KPIs';

  @override
  String get myVehicle => 'My vehicle';

  @override
  String get pendingAssignments => 'Pending assignments';

  @override
  String get documentsLicenses => 'Documents & licenses';

  @override
  String get trackInRealTime => 'Track in real-time';

  @override
  String get viewAllAlerts => 'View all alerts';

  @override
  String get analyticsInsights => 'Analytics & insights';

  @override
  String get quickActions => 'Quick Actions';

  @override
  String get licenseCompliance => 'License & compliance';

  @override
  String get license => 'License';

  @override
  String get expiry => 'Expiry';

  @override
  String get licenseStatus => 'License status';

  @override
  String get expiringSoon => 'Expiring soon';

  @override
  String get valid => 'Valid';

  @override
  String get verification => 'Verification';

  @override
  String get assignment => 'Assignment';

  @override
  String get plate => 'Plate';

  @override
  String get branch2 => 'Branch';

  @override
  String get availability => 'Availability';

  @override
  String get rating => 'Rating';

  @override
  String get assignmentHistory => 'Assignment history';

  @override
  String get performance => 'Performance';

  @override
  String get violations => 'Violations';

  @override
  String get attendance30Days => 'Attendance (30 days)';

  @override
  String get hireDate => 'Hire date';

  @override
  String get experience => 'Experience';

  @override
  String get completion => 'Completion';

  @override
  String get revenue => 'Revenue';

  @override
  String get presentDays => 'Present days';

  @override
  String get assigned => 'Assigned';

  @override
  String realtimeLastUpdate(Object p0, Object p1) {
    return 'Realtime: $p0 · Last update $p1';
  }

  @override
  String get youDoNotHavePermissionTo3 =>
      'You do not have permission to view GPS trip history.';

  @override
  String get thisPeriodIsTakingLongerThan =>
      'This period is taking longer than usual to load. Tap Retry, or choose a shorter range.';

  @override
  String get speed => 'Speed';

  @override
  String get lastGpsUpdate => 'Last GPS update';

  @override
  String get noGpsData => 'No GPS data';

  @override
  String get vehiclesInThisZone => 'Vehicles in this zone';

  @override
  String get recentEvents7Days => 'Recent events (7 days)';

  @override
  String notInsideAnyZone(Object p0) {
    return 'Not inside any zone · $p0';
  }

  @override
  String notInsideAnyZoneNearestCircle(Object p0, Object p1, Object p2) {
    return 'Not inside any zone · nearest circle $p0 ($p1 m) · $p2';
  }

  @override
  String get whyIsThisRequestRejected => 'Why is this request rejected?';

  @override
  String get requestRejected => 'Request rejected';

  @override
  String get convertedToWorkOrder => 'Converted to work order';

  @override
  String get type => 'Type';

  @override
  String get date => 'Date';

  @override
  String get location => 'Location';

  @override
  String get driverNotes => 'Driver notes';

  @override
  String get approved => 'Approved';

  @override
  String get rejection => 'Rejection';

  @override
  String get rejectedBy => 'Rejected by';

  @override
  String get requestApproved => 'Request approved';

  @override
  String get workshop => 'Workshop';

  @override
  String get technician => 'Technician';

  @override
  String get labor => 'Labor';

  @override
  String get parts => 'Parts';

  @override
  String get totalCost2 => 'Total cost';

  @override
  String get created => 'Created';

  @override
  String get start => 'Start';

  @override
  String get techNotes => 'Tech notes';

  @override
  String get describeIssueMin10Chars => 'Describe the issue (min 10 chars)';

  @override
  String get eGOilChange => 'e.g. Oil Change';

  @override
  String get due => 'Due';

  @override
  String get lastService => 'Last service';

  @override
  String get noUpcomingMaintenance =>
      'No upcoming maintenance for your vehicle.';

  @override
  String get inShop => 'In shop';

  @override
  String get overdue => 'Overdue';

  @override
  String get activeWo => 'Active WO';

  @override
  String get destination => 'Destination';

  @override
  String get openAlerts => 'Open alerts';

  @override
  String get scheduled => 'Scheduled';

  @override
  String get live => 'Live';

  @override
  String ofLabel(Object p0, Object p1) {
    return '#$p0 of $p1';
  }

  @override
  String get topPerformerYouQualifyForFleet =>
      'Top performer — you qualify for fleet rewards this period.';

  @override
  String get coachingRecommendedReviewSafetyAndOn =>
      'Coaching recommended — review safety and on-time targets with dispatch.';

  @override
  String get someTelematicsInputsWereUnavailableScore =>
      'Some telematics inputs were unavailable; score uses trips and alerts only.';

  @override
  String get fullName => 'Full name';

  @override
  String get email2 => 'Email';

  @override
  String get organization2 => 'Organization';

  @override
  String get organizationRole2 => 'Organization role';

  @override
  String get department => 'Department';

  @override
  String get jobTitle => 'Job title';

  @override
  String get driverId => 'Driver ID';

  @override
  String get youDoNotHavePermissionTo4 =>
      'You do not have permission to view reports.';

  @override
  String get sessionExpiredPleaseSignInAgain =>
      'Session expired. Please sign in again.';

  @override
  String get couldNotReachServerCheckYour =>
      'Could not reach the server. Check your connection and try again.';

  @override
  String get couldNotLoadThisReportTry =>
      'Could not load this report. Try again.';

  @override
  String get reportType => 'Report type';

  @override
  String get dateRange => 'Date range';

  @override
  String get emulatorSimulator => 'Emulator / simulator';

  @override
  String get rootedAndroid => 'Rooted (Android)';

  @override
  String get jailbrokenIos => 'Jailbroken (iOS)';

  @override
  String get tamperSignals => 'Tamper signals';

  @override
  String get tlsPinningConfigured => 'TLS pinning configured';

  @override
  String get platform => 'Platform';

  @override
  String get model => 'Model';

  @override
  String get package => 'Package';

  @override
  String get installer => 'Installer';

  @override
  String get deviceId => 'Device id';

  @override
  String get environment2 => 'Environment';

  @override
  String get supportEmailIsNotConfiguredFor =>
      'Support email is not configured for this build.';

  @override
  String get locationIsUsedWhileOnDuty =>
      'Location is used while on duty or on active trips for live tracking, navigation, ETA, and safety. Background GPS can be managed from Settings when your role allows. Denying location permission limits navigation and live tracking.';

  @override
  String get actionsQueuedOfflineAttendanceFuelTrips =>
      'Actions queued offline (attendance, fuel, trips, inspections, documents) sync when connectivity returns. Open Sync & Connectivity from Settings when available to review pending or failed items.';

  @override
  String get tripAcceptedNavigateToPickup =>
      'Trip accepted. Navigate to pickup.';

  @override
  String get arrivedAtPickupNotifyPassengerTo =>
      'Arrived at pickup. Notify passenger to board.';

  @override
  String get passengerOnboardNavigateToDropOff =>
      'Passenger onboard. Navigate to drop-off.';

  @override
  String get tripCompletedSuccessfully => 'Trip completed successfully.';

  @override
  String get tripDeclined => 'Trip declined.';

  @override
  String get whyAreYouRejectingThisTrip => 'Why are you rejecting this trip?';

  @override
  String get fare => 'Fare';

  @override
  String get source => 'Source';

  @override
  String get entered => 'Entered';

  @override
  String get exited => 'Exited';

  @override
  String get sosAlert => 'SOS alert';

  @override
  String get onlinePoweredBySheikhgoAi => 'Online · Powered by SheikhGo AI';

  @override
  String get toolsModeSheikhgoAi => 'Tools mode · SheikhGo AI';

  @override
  String get retrying => 'Retrying…';

  @override
  String active2(Object p0) {
    return 'Active ($p0)';
  }

  @override
  String get resolved => 'Resolved';

  @override
  String resolved2(Object p0) {
    return 'Resolved ($p0)';
  }

  @override
  String vehicle(Object p0) {
    return 'Vehicle #$p0';
  }

  @override
  String get operatorLabel => 'operator';

  @override
  String get phoneIsRequired => 'Phone is required';

  @override
  String get codeIsRequired => 'Code is required';

  @override
  String get atLeast6Characters => 'At least 6 characters';

  @override
  String get passwordsDoNotMatch => 'Passwords do not match';

  @override
  String customer(Object p0) {
    return 'Customer #$p0';
  }

  @override
  String get noDriver => 'No driver';

  @override
  String get noVehicle => 'No vehicle';

  @override
  String noMatchesForTryAnotherSearch(Object p0) {
    return 'No matches for “$p0”. Try another search.';
  }

  @override
  String get typeAtLeast2Characters => 'Type at least 2 characters';

  @override
  String get noMatches => 'No matches';

  @override
  String get hereSWhatSOnYour => 'Here\'s what\'s on your schedule';

  @override
  String get fleetCommandOverview => 'Fleet command overview.';

  @override
  String viewAll2(Object p0) {
    return 'View All ($p0)';
  }

  @override
  String get viewAll3 => 'View All';

  @override
  String kmL(Object p0) {
    return '$p0 km/L';
  }

  @override
  String expired3(Object p0) {
    return 'Expired $p0';
  }

  @override
  String expiresInDays(Object p0, Object p1) {
    return 'Expires in $p0 days ($p1)';
  }

  @override
  String expires(Object p0) {
    return 'Expires $p0';
  }

  @override
  String get replace => 'Replace';

  @override
  String get upload => 'Upload';

  @override
  String get currentVehicle => 'current vehicle';

  @override
  String get vehicleTransferred => 'Vehicle transferred';

  @override
  String get reassign => 'Reassign';

  @override
  String get editDriver => 'Edit driver';

  @override
  String get requiredLabel => 'Required';

  @override
  String get enterValidEmail => 'Enter a valid email';

  @override
  String get selectDate => 'Select date';

  @override
  String get saveChanges => 'Save changes';

  @override
  String get createDriver => 'Create driver';

  @override
  String get addYourFirstDriverToBuild =>
      'Add your first driver to build the roster.';

  @override
  String get driversWillAppearHereOnceAdded =>
      'Drivers will appear here once added to the fleet.';

  @override
  String get updating => 'Updating…';

  @override
  String get tapDriverForProfileDocs => 'Tap a driver for profile & docs';

  @override
  String get driverSettlements => 'Driver settlements';

  @override
  String get noSettlementsYet => 'No settlements yet';

  @override
  String expiresD(Object p0, Object p1) {
    return 'Expires $p0 (${p1}d)';
  }

  @override
  String get tripInsight => 'Trip insight';

  @override
  String get thisDriver => 'This driver';

  @override
  String driver3(Object p0) {
    return 'Driver: $p0';
  }

  @override
  String get driverUnassigned2 => 'Driver: Unassigned';

  @override
  String get fleet => 'Fleet';

  @override
  String filter3(Object p0) {
    return 'Filter ($p0)';
  }

  @override
  String get inactive2 => ' · inactive';

  @override
  String get disconnected => 'disconnected';

  @override
  String get noSyncYet => 'no sync yet';

  @override
  String sAgo(Object p0) {
    return '${p0}s ago';
  }

  @override
  String get stopFollow => 'Stop follow';

  @override
  String get followVehicle => 'Follow vehicle';

  @override
  String get pause => 'Pause';

  @override
  String get replayFromStart => 'Replay from start';

  @override
  String get play => 'Play';

  @override
  String parking2(Object p0) {
    return 'Parking ($p0)';
  }

  @override
  String stop2(Object p0) {
    return 'Stop ($p0)';
  }

  @override
  String get hideStopMarkers => 'Hide stop markers';

  @override
  String get showStopMarkers => 'Show stop markers';

  @override
  String get playing => 'Playing';

  @override
  String get finished => 'Finished';

  @override
  String get paused => 'Paused';

  @override
  String get freePan => 'Free pan';

  @override
  String get noTripsFound => 'No trips found';

  @override
  String get noMotionTripsInThisRange => 'No motion trips in this range';

  @override
  String get noTripsInThisRange => 'No trips in this range';

  @override
  String get thereAreNoTripsForSelected =>
      'There are no trips for the selected period.';

  @override
  String get tryAllOrChooseWiderDate =>
      'Try All, or choose a wider date range.';

  @override
  String get notAssigned => 'Not assigned';

  @override
  String get trackerDetailsUnavailablePullToRetry =>
      'Tracker details unavailable. Pull to retry.';

  @override
  String get trackerMayBeOfflineOrAwaiting =>
      'Tracker may be offline or awaiting first fix.';

  @override
  String get followOn => 'Follow on';

  @override
  String get followOff => 'Follow off';

  @override
  String get tracker => 'Tracker';

  @override
  String get online2 => 'ONLINE';

  @override
  String get offline2 => 'OFFLINE';

  @override
  String get following => 'Following';

  @override
  String get follow => 'Follow';

  @override
  String get pickCustomDateTime => 'Pick custom date & time';

  @override
  String get onlyStopsInThisPeriodOpen =>
      'Only stops in this period — open View all to see them.';

  @override
  String get noMotionTripsInThisPeriod => 'No motion trips in this period.';

  @override
  String get trip => 'trip';

  @override
  String get trips2 => 'trips';

  @override
  String get receiptSavedOfflineWillUploadWhen =>
      'Receipt saved offline — will upload when online';

  @override
  String get fuelReceiptUploaded => 'Fuel receipt uploaded';

  @override
  String get saving => 'Saving…';

  @override
  String get submitPumpOrder => 'Submit pump order';

  @override
  String get scanning => 'Scanning…';

  @override
  String get scanReceiptOcr => 'Scan receipt (OCR)';

  @override
  String get enterLiters => 'Enter liters';

  @override
  String alerts2(Object p0) {
    return 'Alerts: $p0';
  }

  @override
  String get alertsOffEditZoneToEnable =>
      'Alerts off — edit the zone to enable enter/exit alerts.';

  @override
  String get inside => 'Inside';

  @override
  String get outside => 'Outside';

  @override
  String get zoneNameIsRequired => 'Zone name is required.';

  @override
  String get noneSelectedZoneWillNotBe =>
      'None selected — zone will not be monitored.';

  @override
  String selected(Object p0) {
    return '$p0 selected';
  }

  @override
  String get selectAll => 'Select all';

  @override
  String get mapView => 'Map view';

  @override
  String get listView => 'List view';

  @override
  String get adjustFiltersOrTapNewZone =>
      'Adjust the filters or tap \"New zone\" to draw one.';

  @override
  String get adjustFiltersOrAskAdminTo =>
      'Adjust the filters, or ask an admin to create zones.';

  @override
  String get inspectionSavedOfflineWillSyncWhen =>
      'Inspection saved offline — will sync when online';

  @override
  String get inspectionSubmitted => 'Inspection submitted';

  @override
  String get selectVehicle2 => 'Select vehicle';

  @override
  String unread(Object p0) {
    return 'Unread ($p0)';
  }

  @override
  String get unread2 => 'Unread';

  @override
  String get customer2 => 'Customer';

  @override
  String get noTripsMatchThisFilter => 'No trips match this filter';

  @override
  String scoreRankOf(Object p0, Object p1, Object p2) {
    return 'Score $p0 · Rank #$p1 of $p2';
  }

  @override
  String score(Object p0, Object p1) {
    return 'Score $p0 · $p1';
  }

  @override
  String areYouSureYouWantTo(Object p0) {
    return 'Are you sure you want to sign out?\n\n$p0';
  }

  @override
  String platformRole2(Object p0) {
    return ', platform role $p0';
  }

  @override
  String get profilePhoto => 'Profile photo';

  @override
  String avatarInitials(Object p0) {
    return 'Avatar initials $p0';
  }

  @override
  String organization(Object p0) {
    return 'Organization #$p0';
  }

  @override
  String rows(Object p0, Object p1) {
    return '$p0 · $p1 rows';
  }

  @override
  String rows2(Object p0) {
    return '$p0 rows';
  }

  @override
  String get blockedOnThisDevice => 'Blocked on this device';

  @override
  String get deviceOk => 'Device OK';

  @override
  String get productionPolicyPreventsUseUntilIssues =>
      'Production policy prevents use until issues are resolved';

  @override
  String get integrityChecksPassedForCurrentPolicy =>
      'Integrity checks passed for current policy';

  @override
  String get sendDetailsToSupport => 'Send details to support';

  @override
  String get emailUnavailableAskYourAdministrator =>
      'Email unavailable — ask your administrator';

  @override
  String get permissionsAndTrackingStatus => 'Permissions and tracking status';

  @override
  String get howLocationIsUsedForTrips => 'How location is used for trips';

  @override
  String get viewQueueRetryFailedItems => 'View queue, retry failed items';

  @override
  String get howOfflineActionsSync => 'How offline actions sync';

  @override
  String get notTracking => 'Not tracking';

  @override
  String company(Object p0) {
    return 'Company #$p0';
  }

  @override
  String get couldNotEnableNotificationsAllowPermission =>
      'Could not enable notifications. Allow permission in system Settings, or add android/app/google-services.json and rebuild.';

  @override
  String get never => 'Never';

  @override
  String get syncing => 'Syncing…';

  @override
  String get synchronizationInProgress => 'Synchronization in progress';

  @override
  String get trackingActive => 'Tracking active';

  @override
  String get enterCurrentPassword => 'Enter current password';

  @override
  String get enterNewPassword => 'Enter new password';

  @override
  String get minimum8Characters => 'Minimum 8 characters';

  @override
  String get noDriverSettlementsYet => 'No driver settlements yet';

  @override
  String get generateDraftsInErpSettlementsThis =>
      'Generate drafts in ERP Settlements — this list is payables visibility only.';

  @override
  String get settlementsWillAppearHereWhenPayroll =>
      'Settlements will appear here when payroll drafts are generated.';

  @override
  String get noTripsYet => 'No trips yet';

  @override
  String get noMatchingTrips => 'No matching trips';

  @override
  String get assignedTripsWillShowUpHere =>
      'Assigned trips will show up here when dispatch sends them.';

  @override
  String get tryDifferentSearch => 'Try a different search.';

  @override
  String get sosSentToDispatch => 'SOS sent to dispatch.';

  @override
  String sent(Object p0) {
    return 'Sent ($p0).';
  }

  @override
  String get listening => 'Listening…';

  @override
  String get tapToSpeak => 'Tap to speak';

  @override
  String get sending => 'Sending…';

  @override
  String get sendToDispatch => 'Send to dispatch';

  @override
  String get tryAgain => 'Try again';

  @override
  String get vehicles => 'Vehicles';

  @override
  String get trips => 'Trips';

  @override
  String get more => 'More';

  @override
  String get inbox => 'Inbox';

  @override
  String get profile => 'Profile';

  @override
  String get drivers => 'السائقون';

  @override
  String get bookings => 'Bookings';

  @override
  String get map => 'Map';

  @override
  String get fuel => 'Fuel';

  @override
  String get alerts => 'التنبيهات';

  @override
  String get finance => 'Finance';

  @override
  String get reports => 'Reports';

  @override
  String get users => 'Users';

  @override
  String get fuelAnalytics => 'Fuel analytics';

  @override
  String get assignments => 'Assignments';

  @override
  String get maintenance => 'Maintenance';

  @override
  String get geofences => 'Geofences';

  @override
  String get parking => 'Parking';

  @override
  String get gpsTrips => 'GPS trips';

  @override
  String get gpsCommands => 'GPS commands';

  @override
  String get incidentCenter => 'Incident center';

  @override
  String get mileage => 'Mileage';

  @override
  String get fleetAlerts => 'Fleet Alerts';

  @override
  String get myEarnings => 'My earnings';

  @override
  String get settlements => 'Settlements';

  @override
  String get help => 'Help';

  @override
  String get fleetLiveMap => 'Fleet live map';

  @override
  String get myTracking => 'My tracking';

  @override
  String get documents => 'Documents';

  @override
  String get inspection => 'Inspection';

  @override
  String get earnings => 'Earnings';

  @override
  String get myPerformance => 'My performance';

  @override
  String get timeline => 'Timeline';

  @override
  String get fatigueCheck => 'Fatigue check';

  @override
  String get aiAssistant => 'AI Assistant';

  @override
  String get aiInsights => 'AI insights';

  @override
  String get support => 'Support';

  @override
  String get about => 'About';

  @override
  String debugTipBlockemulatorsEnv(Object p0, Object p1) {
    return 'Debug tip: blockEmulators=$p0 ENV=$p1';
  }

  @override
  String get recheck => 'Recheck';

  @override
  String get criticalAlerts => 'Critical alerts';

  @override
  String get overSpeeding => 'Over speeding';

  @override
  String get tryAsking => 'Try asking';

  @override
  String get shuffleSuggestions => 'Shuffle suggestions';

  @override
  String get howCanIHelpYouToday => 'How can I help you today?';

  @override
  String get askAnythingAboutYourFleetVehicles =>
      'Ask anything about your fleet, vehicles, trips, drivers, alerts, or reports.';

  @override
  String get sheikhgo => 'SheikhGo';

  @override
  String get beta => 'Beta';

  @override
  String get fleetSummary => 'Fleet summary';

  @override
  String vehicles2(Object p0) {
    return '$p0 vehicles';
  }

  @override
  String get moving => 'Moving';

  @override
  String get idle => 'Idle';

  @override
  String get clearFilters => 'Clear Filters';

  @override
  String get allClear => 'All Clear!';

  @override
  String get noResolvedAlerts => 'No resolved alerts';

  @override
  String noAlerts(Object p0) {
    return 'No $p0 Alerts';
  }

  @override
  String get noMatchingAlerts => 'No matching alerts';

  @override
  String critical(Object p0) {
    return 'Critical ($p0)';
  }

  @override
  String warning(Object p0) {
    return 'Warning ($p0)';
  }

  @override
  String info(Object p0) {
    return 'Info ($p0)';
  }

  @override
  String get back => 'Back';

  @override
  String vehicles3(Object p0, Object p1) {
    return '$p0 • $p1 vehicles';
  }

  @override
  String get noGpsCoordinatesForThisIncident =>
      'No GPS coordinates for this incident.';

  @override
  String geofence(Object p0) {
    return 'Geofence: $p0';
  }

  @override
  String get telemetry => 'Telemetry';

  @override
  String get speedRecorded => 'Speed recorded';

  @override
  String get speedLimit => 'Speed limit';

  @override
  String get coordinates => 'Coordinates';

  @override
  String get detected => 'Detected';

  @override
  String get vehicleDriver => 'Vehicle & driver';

  @override
  String get incidentTimeline => 'Incident timeline';

  @override
  String priorNotes(Object p0) {
    return 'Prior notes: $p0';
  }

  @override
  String get dispatcherResolution => 'Dispatcher resolution';

  @override
  String get resolutionNotes => 'Resolution notes';

  @override
  String assignedToAssignmentIsIndependentOf(Object p0, Object p1) {
    return 'Assigned to $p0$p1 — assignment is independent of acknowledgement.';
  }

  @override
  String get acknowledge => 'Acknowledge';

  @override
  String get assignAlert => 'Assign alert';

  @override
  String get assigneeName => 'Assignee name';

  @override
  String get eGSara => 'e.g. Sara';

  @override
  String get assign => 'Assign';

  @override
  String assignedTo(Object p0) {
    return 'Assigned to $p0';
  }

  @override
  String get resolve => 'Resolve';

  @override
  String get archive => 'Archive';

  @override
  String get alert => 'Alert';

  @override
  String get forgotPassword => 'Forgot password';

  @override
  String get resetViaPhone => 'Reset via phone';

  @override
  String get enterPhoneNumberOnYourDriver =>
      'Enter the phone number on your driver account. If it matches, we send a reset code.';

  @override
  String get phone => 'Phone';

  @override
  String get sendResetCode => 'Send reset code';

  @override
  String get backToLogin => 'Back to login';

  @override
  String get passwordUpdatedSignInWithYour =>
      'Password updated. Sign in with your new password.';

  @override
  String get resetPassword => 'Reset password';

  @override
  String get chooseNewPassword => 'Choose a new password';

  @override
  String get enterResetCodeFromSmsAnd =>
      'Enter the reset code from SMS and choose a new password.';

  @override
  String get resetCode => 'Reset code';

  @override
  String get newPassword => 'New password';

  @override
  String get confirmPassword => 'Confirm password';

  @override
  String get updatePassword => 'Update password';

  @override
  String get sessionExpired => 'Session expired';

  @override
  String get yourSignInExpiredOrIs =>
      'Your sign-in expired or is no longer valid. Sign in again to continue monitoring the fleet.';

  @override
  String get signInAgain => 'Sign in again';

  @override
  String get driverAssigned => 'Driver assigned';

  @override
  String get vehicleAssigned => 'Vehicle assigned';

  @override
  String get tripCreated => 'Trip created';

  @override
  String get bookingConfirmed => 'Booking confirmed';

  @override
  String get bookingDetail => 'Booking detail';

  @override
  String get confirmBooking => 'Confirm booking';

  @override
  String get driver => 'Driver';

  @override
  String get createOpsTrip => 'Create ops trip';

  @override
  String get dispatchQueue => 'Dispatch queue';

  @override
  String get searchBookingCustomerRoute => 'Search booking, customer, route…';

  @override
  String get noBookingsInQueue => 'No bookings in queue';

  @override
  String get newOrFilteredBookingsWillAppear =>
      'New or filtered bookings will appear here when created.';

  @override
  String get assignDriver => 'Assign driver';

  @override
  String get noDriversAvailable => 'No drivers available';

  @override
  String get vehicleAlreadyAssigned => 'Vehicle already assigned';

  @override
  String isAssignedToReassigningWillTransfer(Object p0, Object p1, Object p2) {
    return '$p0 ($p1) is assigned to $p2. Reassigning will transfer this vehicle to the selected driver.';
  }

  @override
  String get transfer => 'Transfer';

  @override
  String get assignVehicle => 'Assign vehicle';

  @override
  String get noVehiclesAvailable => 'No vehicles available';

  @override
  String get todaySTrips => 'Today\'s Trips';

  @override
  String get completed => 'Completed';

  @override
  String get remaining => 'Remaining';

  @override
  String get licSoon => 'Lic. soon';

  @override
  String get licExpired => 'Lic. expired';

  @override
  String get fuelMo => 'Fuel (mo)';

  @override
  String get maintMo => 'Maint. (mo)';

  @override
  String get fuelToday => 'Fuel today';

  @override
  String get recentActivity => 'Recent Activity';

  @override
  String get refresh => 'Refresh';

  @override
  String get loadingActivity => 'Loading activity…';

  @override
  String get noRecentActivityYet => 'No recent activity yet';

  @override
  String get tracking => 'Tracking';

  @override
  String get voice => 'Voice';

  @override
  String get liveMap => 'Live Map';

  @override
  String get docs => 'Docs';

  @override
  String get serverUnavailableCheckYourConnectionAnd =>
      'Server unavailable — check your connection and pull to refresh.';

  @override
  String get viewYourTripAndAttendanceTimeline =>
      'View your trip and attendance timeline';

  @override
  String get createTrip => 'Create Trip';

  @override
  String get assignVehicle2 => 'Assign Vehicle';

  @override
  String get liveTrips => 'Live trips';

  @override
  String get availableDrivers => 'Available drivers';

  @override
  String get delayed => 'Delayed';

  @override
  String get onDuty => 'On Duty';

  @override
  String get tripsToday => 'Trips Today';

  @override
  String vehicles4(Object p0) {
    return '$p0 Vehicles';
  }

  @override
  String onlineTapToOpenMap(Object p0) {
    return '$p0 online · tap to open map';
  }

  @override
  String get searchVehiclesDriversTripsBookings =>
      'Search vehicles, drivers, trips, bookings...';

  @override
  String get plateDriverTripBooking => 'Plate, driver, trip, booking…';

  @override
  String get viewFleet => 'View fleet';

  @override
  String get noVehiclesFlaggedRightNow => 'No vehicles flagged right now';

  @override
  String get activeCompany => 'Active company';

  @override
  String branch(Object p0) {
    return 'Branch · $p0';
  }

  @override
  String get companySwitchingIsManagedFromYour =>
      'Company switching is managed from your organization settings.';

  @override
  String get platformAdminShowingThisTenantS =>
      'Platform admin — showing this tenant’s operational view. Multi-tenant KPIs come in a later release.';

  @override
  String get fleetActivity => 'Fleet Activity';

  @override
  String get viewReport => 'View Report';

  @override
  String get totalVehicles => 'Total Vehicles';

  @override
  String updated(Object p0) {
    return 'Updated $p0';
  }

  @override
  String get noVehiclesInFleet => 'No vehicles in fleet';

  @override
  String get addVehiclesToSeeLiveGps =>
      'Add vehicles to see live GPS health and tracking data.';

  @override
  String get liveFleetMap => 'Live Fleet Map';

  @override
  String get openMap => 'Open Map';

  @override
  String movingIdle(Object p0, Object p1) {
    return '$p0 moving · $p1 idle';
  }

  @override
  String get noLivePositionsYet => 'No live positions yet';

  @override
  String get aiCopilot => 'AI Copilot';

  @override
  String get askAboutVehiclesTripsOrAlerts =>
      'Ask about vehicles, trips, or alerts…';

  @override
  String get askAi => 'Ask AI';

  @override
  String get alertsRequiringAttention => 'Alerts Requiring Attention';

  @override
  String get noOpenAlertsRequiringAttention =>
      'No open alerts requiring attention';

  @override
  String get fuelToday2 => 'Fuel (Today)';

  @override
  String get driverAttendance => 'Driver Attendance';

  @override
  String get earningsThisWeek => 'Earnings this week';

  @override
  String get monthlyFuel => 'Monthly Fuel';

  @override
  String today(Object p0) {
    return 'Today\n$p0';
  }

  @override
  String efficiency(Object p0) {
    return 'Efficiency\n$p0';
  }

  @override
  String litersL(Object p0) {
    return 'Liters\n$p0 L';
  }

  @override
  String get noLiveTripsRightNow => 'No live trips right now';

  @override
  String get allScheduledTripsHaveDriverAnd =>
      'All scheduled trips have driver and vehicle';

  @override
  String get viewAll => 'View all';

  @override
  String cnicOnFile(Object p0) {
    return 'CNIC on file: $p0';
  }

  @override
  String get driverDocuments => 'Driver documents';

  @override
  String get vehicleDocuments => 'Vehicle documents';

  @override
  String get missing => 'Missing';

  @override
  String get expiring => 'Expiring';

  @override
  String get expired => 'Expired';

  @override
  String get preview => 'Preview';

  @override
  String get assignVehicleToUpload => 'Assign a vehicle to upload';

  @override
  String get couldNotOpenDocument => 'Could not open document';

  @override
  String get camera => 'Camera';

  @override
  String get gallery => 'Gallery';

  @override
  String get documentUploaded => 'Document uploaded';

  @override
  String get reassignVehicle => 'Reassign vehicle?';

  @override
  String replaceWithAnotherVehicle(Object p0) {
    return 'Replace $p0 with another vehicle?';
  }

  @override
  String get continueLabel => 'Continue';

  @override
  String get unassignVehicle => 'Unassign vehicle?';

  @override
  String get thisDriverWillHaveNoAssigned =>
      'This driver will have no assigned vehicle.';

  @override
  String get unassign => 'Unassign';

  @override
  String get vehicleUnassigned => 'Vehicle unassigned';

  @override
  String get updateStatus => 'Update status';

  @override
  String status2(Object p0) {
    return 'Status → $p0';
  }

  @override
  String get available => 'Available';

  @override
  String get onTrip => 'On trip';

  @override
  String get offDuty => 'Off duty';

  @override
  String get onLeave => 'On leave';

  @override
  String get suspended => 'Suspended';

  @override
  String get documentsAndVerification => 'Documents and verification';

  @override
  String get vehicleBranchAvailability => 'Vehicle, branch, availability';

  @override
  String get recentVehicleTransfers => 'Recent vehicle transfers';

  @override
  String get assignmentHistoryUnavailable => 'Assignment history unavailable';

  @override
  String get noAssignmentHistoryYet => 'No assignment history yet';

  @override
  String get performanceUnavailable => 'Performance unavailable';

  @override
  String get noViolationsLoaded => 'No violations loaded';

  @override
  String get noViolationsOnRecord => 'No violations on record';

  @override
  String get noAttendanceLoaded => 'No attendance loaded';

  @override
  String get noDocumentsLoaded => 'No documents loaded';

  @override
  String get noDocumentsOnFile => 'No documents on file';

  @override
  String get licenseExpiryIsRequired => 'License expiry is required';

  @override
  String get dateOfBirthIsRequired => 'Date of birth is required';

  @override
  String get driverUpdated => 'Driver updated';

  @override
  String get driverCreated => 'Driver created';

  @override
  String get firstName => 'First name *';

  @override
  String get lastName => 'Last name *';

  @override
  String get phone2 => 'Phone *';

  @override
  String get email => 'Email *';

  @override
  String get licenseNumber => 'License number *';

  @override
  String get licenseExpiry => 'License expiry *';

  @override
  String get dateOfBirth => 'Date of birth *';

  @override
  String get address => 'Address';

  @override
  String get emergencyContactName => 'Emergency contact name';

  @override
  String get emergencyContactPhone => 'Emergency contact phone';

  @override
  String currentStatus(Object p0) {
    return 'Current status: $p0';
  }

  @override
  String get addDriver => 'Add driver';

  @override
  String get searchNamePhonePlate => 'Search name, phone, plate…';

  @override
  String get noMatchingDrivers => 'No matching drivers';

  @override
  String get tryAnotherStatusLicenseAlertOr =>
      'Try another status, license alert, or clear search.';

  @override
  String get clearFilters2 => 'Clear filters';

  @override
  String get noDriversYet => 'No drivers yet';

  @override
  String get total => 'Total';

  @override
  String get gpsOnline => 'GPS online';

  @override
  String get pending => 'Pending';

  @override
  String get incidents => 'Incidents';

  @override
  String expired2(Object p0) {
    return '$p0 expired';
  }

  @override
  String expiring2(Object p0) {
    return '$p0 expiring';
  }

  @override
  String get roster => 'Roster';

  @override
  String get topDrivers => 'Top drivers';

  @override
  String get byRatingComplianceScore => 'By rating / compliance score';

  @override
  String top(Object p0) {
    return 'Top $p0';
  }

  @override
  String get noRankingAvailableYetTopDrivers =>
      'No ranking available yet. Top Drivers blend GPS safety (60%) with compliance (40%), same as ERP.';

  @override
  String get ownerEarnings => 'Owner earnings';

  @override
  String get yourRemainingShare => 'Your remaining share';

  @override
  String tripGrossPkrDriverSharePkr(Object p0, Object p1) {
    return 'Trip gross PKR $p0 − driver share PKR $p1';
  }

  @override
  String get tripGross => 'Trip gross';

  @override
  String get driverShare => 'Driver share';

  @override
  String get today2 => 'Today';

  @override
  String get thisWeek => 'This week';

  @override
  String get thisMonth => 'This month';

  @override
  String get breakdown => 'Breakdown';

  @override
  String get completedTrips => 'Completed trips';

  @override
  String get fuelCost => 'Fuel cost';

  @override
  String get settlementsInRange => 'Settlements in range';

  @override
  String get driverShareSource => 'Driver share source';

  @override
  String get dailySplit => 'Daily split';

  @override
  String pkr(Object p0, Object p1, Object p2) {
    return '$p0$p1 · PKR $p2';
  }

  @override
  String get loading => 'Loading…';

  @override
  String get tapToOpen => 'Tap to open';

  @override
  String get paid => 'Paid';

  @override
  String get last7Days => 'Last 7 days';

  @override
  String get last30Days => 'Last 30 days';

  @override
  String get allTime => 'All time';

  @override
  String get todayLabel => 'Today';

  @override
  String pkrThisWeek(Object p0) {
    return 'PKR $p0 this week';
  }

  @override
  String get distance => 'Distance';

  @override
  String get hoursWorked => 'Hours worked';

  @override
  String get allowancesRange => 'Allowances (range)';

  @override
  String get evDocuments => 'EV & documents';

  @override
  String get noElectricVehicleAssigned => 'No electric vehicle assigned';

  @override
  String get batteryViewAppearsWhenYourActive =>
      'Battery view appears when your active vehicle is Electric.';

  @override
  String batteryEstKm(Object p0, Object p1) {
    return '$p0% battery · est. $p1 km';
  }

  @override
  String get noLiveBatteryReading => 'No live battery reading';

  @override
  String get rangeAlertPlanCharging => 'Range alert — plan charging';

  @override
  String get chargingStations => 'Charging stations';

  @override
  String couldNotLoadEvStatus(Object p0) {
    return 'Could not load EV status: $p0';
  }

  @override
  String get noExpiringDocumentsOnYourAssigned =>
      'No expiring documents on your assigned vehicle.';

  @override
  String documents2(Object p0) {
    return 'Documents: $p0';
  }

  @override
  String get fatigueMonitor => 'Fatigue monitor';

  @override
  String get couldNotLoadFatiguePrompt => 'Could not load fatigue prompt';

  @override
  String get acknowledgedStayAlert => 'Acknowledged — stay alert';

  @override
  String get fatigueAlert => 'Fatigue alert';

  @override
  String get noActiveFatiguePrompt => 'No active fatigue prompt';

  @override
  String respondWithinS(Object p0) {
    return 'Respond within ${p0}s';
  }

  @override
  String get iAmAlert => 'I am alert';

  @override
  String isAssignedToContinueAndTransfer(Object p0, Object p1) {
    return '$p0 is assigned to $p1. Continue and transfer?';
  }

  @override
  String get unassignDriver => 'Unassign driver?';

  @override
  String willBeRemovedFrom(Object p0, Object p1) {
    return '$p0 will be removed from $p1.';
  }

  @override
  String get driverUnassigned => 'Driver unassigned';

  @override
  String get vehicleAssignments => 'Vehicle assignments';

  @override
  String assignedOpen(Object p0, Object p1) {
    return '$p0 assigned · $p1 open';
  }

  @override
  String get searchVehicleOrDriver => 'Search vehicle or driver…';

  @override
  String get noVehiclesMatch => 'No vehicles match';

  @override
  String get tryAnotherFilterOrSearch => 'Try another filter or search.';

  @override
  String get companyFilter => 'Company filter';

  @override
  String get liveMap2 => 'Live map';

  @override
  String get searchPlateNameDriver => 'Search plate, name, driver…';

  @override
  String get filter => 'Filter';

  @override
  String get filterByCompany => 'Filter by company';

  @override
  String get defaultAllCompaniesCrossTenant =>
      'Default: All Companies (cross-tenant)';

  @override
  String get allCompanies => 'All Companies';

  @override
  String get noCompaniesAvailable => 'No companies available.';

  @override
  String vehicles5(Object p0, Object p1) {
    return '$p0 vehicles$p1';
  }

  @override
  String get findVehicle => 'Find vehicle';

  @override
  String get refreshFit => 'Refresh & fit';

  @override
  String get noVehiclesWithGpsPositions0 =>
      'No vehicles with GPS positions (0 vehicles)';

  @override
  String get zoomIn => 'Zoom in';

  @override
  String get zoomOut => 'Zoom out';

  @override
  String get mapType => 'Map type';

  @override
  String get searchVehicle => 'Search vehicle';

  @override
  String get previousTrip => 'Previous trip';

  @override
  String get stepBack => 'Step back';

  @override
  String get previousEvent => 'Previous event';

  @override
  String get nextEvent => 'Next event';

  @override
  String get stepForward => 'Step forward';

  @override
  String get nextTrip => 'Next trip';

  @override
  String playbackSpeedX(Object p0) {
    return 'Playback speed ${p0}x';
  }

  @override
  String get playbackSpeed => 'Playback speed';

  @override
  String filter2(Object p0) {
    return 'Filter $p0';
  }

  @override
  String get noEventsInThisTrip => 'No events in this trip';

  @override
  String get legend => 'Legend';

  @override
  String get travelled => 'Travelled';

  @override
  String get stopVisited => 'Stop visited';

  @override
  String get stopUpcoming => 'Stop upcoming';

  @override
  String get route => 'Route';

  @override
  String get recenterVehicle => 'Recenter vehicle';

  @override
  String get fitRoute => 'Fit route';

  @override
  String get mapLayers => 'Map layers';

  @override
  String get standard => 'Standard';

  @override
  String get satellite => 'Satellite';

  @override
  String get needAtLeast2GpsPoints => 'Need at least 2 GPS points to play';

  @override
  String get mapIsStillLoadingTryAgain =>
      'Map is still loading. Try again in a moment.';

  @override
  String get noGpsPositionAvailableToCenter =>
      'No GPS position available to center on.';

  @override
  String get maxRangeIs7Days => 'Max range is 7 days.';

  @override
  String get coordinatesCopied => 'Coordinates copied';

  @override
  String get noStopsInThisRange => 'No stops in this range';

  @override
  String stopsParking(Object p0) {
    return 'Stops & parking ($p0)';
  }

  @override
  String get tripAnalytics => 'Trip analytics';

  @override
  String stopsParking2(Object p0) {
    return '$p0 stops & parking';
  }

  @override
  String get openListForAddressTimeAnd =>
      'Open list for address, time, and duration';

  @override
  String get explainThisTrip => 'Explain this trip';

  @override
  String get close => 'Close';

  @override
  String get tripSummary => 'Trip summary';

  @override
  String get resolvingExactLocation => 'Resolving exact location…';

  @override
  String get viewOnGoogleMaps => 'View on Google Maps';

  @override
  String get moreActions => 'More actions';

  @override
  String get tripStatistics => 'Trip statistics';

  @override
  String get stopsParking3 => 'Stops & parking';

  @override
  String get backToTripList => 'Back to trip list';

  @override
  String get playFullRange => 'Play full range';

  @override
  String get shareSummary => 'Share summary';

  @override
  String get shareTripReport => 'Share trip report';

  @override
  String get exportGpx => 'Export GPX';

  @override
  String get exportKml => 'Export KML';

  @override
  String get exportCsv => 'Export CSV';

  @override
  String get copyCoordinates => 'Copy coordinates';

  @override
  String xKm(Object p0, Object p1) {
    return '${p0}x · $p1 km';
  }

  @override
  String get eventFilters => 'Event filters';

  @override
  String get eventTimeline => 'Event timeline';

  @override
  String stops(Object p0) {
    return '$p0 stops';
  }

  @override
  String get motion => 'Motion';

  @override
  String get stops2 => 'Stops';

  @override
  String get all => 'All';

  @override
  String get loadingTrips => 'Loading trips...';

  @override
  String get showAllTrips => 'Show all trips';

  @override
  String get tripHistory => 'Trip history';

  @override
  String get gpsAccessRequired => 'GPS access required';

  @override
  String get youDoNotHavePermissionTo =>
      'You do not have permission to view trip history or playback. Ask an admin for GPS.View.';

  @override
  String get accessDenied => 'Access denied';

  @override
  String get loadingTrip => 'Loading trip...';

  @override
  String get noGpsPointsForThisTrip => 'No GPS points for this trip.';

  @override
  String get backToTrips => 'Back to trips';

  @override
  String get yesterday => 'Yesterday';

  @override
  String get last24Hours => 'Last 24 hours';

  @override
  String get last3Days => 'Last 3 days';

  @override
  String get last6Hours => 'Last 6 hours';

  @override
  String get customRange => 'Custom range';

  @override
  String get duration => 'Duration';

  @override
  String get avg => 'Avg';

  @override
  String get max => 'Max';

  @override
  String get filterVehicles => 'Filter Vehicles';

  @override
  String get ignition => 'Ignition';

  @override
  String get gpsSignal => 'GPS Signal';

  @override
  String get clearAll => 'Clear all';

  @override
  String get apply => 'Apply';

  @override
  String driver2(Object p0) {
    return 'Driver: $p0';
  }

  @override
  String lastSeen(Object p0) {
    return 'Last seen: $p0';
  }

  @override
  String get notReportingRecently => '⚠ Not reporting recently';

  @override
  String get view => 'View →';

  @override
  String get callDriver => 'Call driver';

  @override
  String get whatsappDriver => 'WhatsApp driver';

  @override
  String get emergencyContact => 'Emergency contact';

  @override
  String get call => 'Call';

  @override
  String get whatsapp => 'WhatsApp';

  @override
  String get emergency => 'Emergency';

  @override
  String get noLiveGpsPositionYet => 'No live GPS position yet';

  @override
  String get retryTrackerDetails => 'Retry tracker details';

  @override
  String get trackerDetailsFailedToLoad => 'Tracker details failed to load.';

  @override
  String get centerVehicle => 'Center vehicle';

  @override
  String get fullScreen => 'Full screen';

  @override
  String get engineGpsCommands => 'Engine / GPS commands';

  @override
  String get exitFullScreen => 'Exit full screen';

  @override
  String kmH(Object p0, Object p1) {
    return '$p0 · $p1 km/h';
  }

  @override
  String get youDoNotHavePermissionTo2 =>
      'You do not have permission to view playback history. Ask an admin for GPS.View.';

  @override
  String get playbackHistory => 'Playback History';

  @override
  String get selectPeriodReviewTripsThenOpen =>
      'Select a period, review trips, then open the map player.';

  @override
  String get selectPeriod => 'Select a period';

  @override
  String get recentTrips => 'Recent Trips';

  @override
  String get viewPlayback => 'View Playback';

  @override
  String get customDateTime => 'Custom date & time';

  @override
  String available2(Object p0, Object p1) {
    return '$p0 $p1 available';
  }

  @override
  String kmTravelledDriving(Object p0, Object p1) {
    return '$p0 km travelled · $p1 driving';
  }

  @override
  String get lastActivity => 'Last activity';

  @override
  String km(Object p0, Object p1) {
    return '$p0 km · $p1';
  }

  @override
  String kmAvg(Object p0, Object p1, Object p2) {
    return '$p0 km · $p1 · Avg $p2';
  }

  @override
  String get noGpsHistory => 'No GPS history';

  @override
  String get noGpsPositionsWereRecordedFor =>
      'No GPS positions were recorded for this vehicle during the selected period.';

  @override
  String get changeDateRange => 'Change date range';

  @override
  String get couldNotLoadPlaybackHistory => 'Could not load playback history';

  @override
  String get takePhoto => 'Take Photo';

  @override
  String get chooseFromGallery => 'Choose from Gallery';

  @override
  String get removePhoto => 'Remove photo';

  @override
  String get addReceiptPhotoFirst => 'Add a receipt photo first';

  @override
  String get couldNotReadAmountsEnterDetails =>
      'Could not read amounts — enter details manually';

  @override
  String ocrFilledFieldsConfidenceReviewBefore(Object p0) {
    return 'OCR filled fields ($p0% confidence) — review before submit';
  }

  @override
  String get selectVehicle => 'Select a vehicle';

  @override
  String get enterLitersOrderedAtPump => 'Enter liters ordered at the pump';

  @override
  String get receiptPhotoIsRequired => 'Receipt photo is required';

  @override
  String get checkOdometer => 'Check the odometer';

  @override
  String saveAnyway(Object p0) {
    return '$p0\n\nSave anyway?';
  }

  @override
  String get edit => 'Edit';

  @override
  String get saveAnyway2 => 'Save anyway';

  @override
  String get noVehiclesAvailableAssignVehicleTo =>
      'No vehicles available. Assign a vehicle to a trip first.';

  @override
  String get logLitersAtPump => 'Log liters at pump';

  @override
  String get afterYouLeaveStationObdFuel =>
      'After you leave the station, OBD fuel level is checked against this order.';

  @override
  String get litersOrdered => 'Liters ordered';

  @override
  String get stationOptional => 'Station (optional)';

  @override
  String get fullReceipt => 'Full receipt';

  @override
  String get fuelType => 'Fuel Type';

  @override
  String get liters => 'Liters';

  @override
  String get priceLiter => 'Price / Liter';

  @override
  String get totalCost => 'Total Cost';

  @override
  String get odometerReading => 'Odometer Reading';

  @override
  String get stationName => 'Station Name';

  @override
  String get eGPsoShellMain => 'e.g. PSO Shell Main';

  @override
  String get uploadReceipt => 'Upload Receipt';

  @override
  String get recentReceipts => 'Recent receipts';

  @override
  String get noFuelReceiptsYet => 'No fuel receipts yet.';

  @override
  String get tapToPreviewCompressed => 'Tap to preview · compressed';

  @override
  String get addReceiptPhotoRequired => 'Add receipt photo (required)';

  @override
  String get cameraOrGalleryAutoCompressed =>
      'Camera or gallery · auto-compressed';

  @override
  String get receiptPreview => 'Receipt preview';

  @override
  String get receipt => 'Receipt';

  @override
  String get backgroundLocation => 'Background location';

  @override
  String get sheikhgoTrackingCollectsYourPreciseLocation =>
      'SheikhGo Tracking collects your precise location while a trip is active, including when the app is in the background or the screen is off.\n\nThis is used only for live trip and fleet GPS tracking so dispatch can see your vehicle location. Location sharing stops when you end tracking.\n\nOn the next screen, choose “Allow all the time” (or Always) so tracking can continue reliably.';

  @override
  String get notNow => 'Not now';

  @override
  String get deviceHealth => 'Device health';

  @override
  String get commands => 'Commands';

  @override
  String get deviceCommands => 'Device commands';

  @override
  String get editZone => 'Edit zone';

  @override
  String sincePosition(Object p0, Object p1, Object p2) {
    return '$p0 since $p1 · position $p2';
  }

  @override
  String get deleteZone => 'Delete zone?';

  @override
  String andItsAssignmentsAndAlertRules(Object p0) {
    return '\"$p0\" and its assignments and alert rules will be removed. Past alerts are kept.';
  }

  @override
  String get delete => 'Delete';

  @override
  String get deleteZone2 => 'Delete zone';

  @override
  String get circle => 'Circle';

  @override
  String get polygon => 'Polygon';

  @override
  String get rect => 'Rect';

  @override
  String radiusM(Object p0) {
    return 'Radius: $p0 m';
  }

  @override
  String get undoPoint => 'Undo point';

  @override
  String get clearShape => 'Clear shape';

  @override
  String get zoneName => 'Zone name';

  @override
  String get category => 'Category';

  @override
  String get vehiclesToWatch => 'Vehicles to watch';

  @override
  String get alertOnEnter => 'Alert on enter';

  @override
  String get alertOnExit => 'Alert on exit';

  @override
  String get inactiveZonesAreNotMonitored =>
      'Inactive zones are not monitored.';

  @override
  String get descriptionOptional => 'Description (optional)';

  @override
  String vehicles6(Object p0) {
    return 'Vehicles ($p0)';
  }

  @override
  String get done => 'Done';

  @override
  String get searchVehicles => 'Search vehicles';

  @override
  String get noVehiclesFound => 'No vehicles found.';

  @override
  String get newZone => 'New zone';

  @override
  String get geofencingAddOnNotEnabled => 'Geofencing add-on not enabled';

  @override
  String get checkAgain => 'Check again';

  @override
  String get searchZones => 'Search zones';

  @override
  String get noGeofencesMatch => 'No geofences match';

  @override
  String get noGeofencesMatchCurrentFilters =>
      'No geofences match the current filters.';

  @override
  String get gpsCommands2 => 'GPS Commands';

  @override
  String get deviceCommandsAreRestrictedToSuper =>
      'Device commands are restricted to Super Admin.';

  @override
  String get selectVehicleToManageGpsCommands =>
      'Select a vehicle to manage GPS commands remotely.';

  @override
  String get noVehiclesWithGps => 'No vehicles with GPS';

  @override
  String get fuelDashboard => 'Fuel dashboard';

  @override
  String get openVehicleFuelTabForPer =>
      'Open a vehicle → Fuel tab for per-vehicle history. Theft and refill detection follow GPS analytics when telemetry is available.';

  @override
  String get mileageDashboard => 'Mileage dashboard';

  @override
  String km2(Object p0) {
    return '$p0 km';
  }

  @override
  String avgDailyKm(Object p0) {
    return 'Avg daily: $p0 km';
  }

  @override
  String drivingMin(Object p0) {
    return 'Driving: $p0 min';
  }

  @override
  String get openVehicleHistoryPlaybackForRoute =>
      'Open vehicle history playback for route-level mileage and trip trends.';

  @override
  String get noGpsTripsInThisRange => 'No GPS trips in this range';

  @override
  String get selectAnotherDateRangeOrPull =>
      'Select another date range or pull to refresh.';

  @override
  String min(Object p0) {
    return '$p0 min';
  }

  @override
  String maxKmH(Object p0) {
    return 'max $p0 km/h';
  }

  @override
  String get jumpToLiveAlertQueuesFiltered =>
      'Jump to live alert queues filtered by incident type.';

  @override
  String get scopedFleetQueriesRunOnServer =>
      'Scoped fleet queries run on the server. Open Copilot for free-form chat.';

  @override
  String get openAiCopilot => 'Open AI Copilot';

  @override
  String get vehicleInspection => 'Vehicle Inspection';

  @override
  String complete(Object p0) {
    return 'Complete: $p0';
  }

  @override
  String get odometerReading2 => 'Odometer reading';

  @override
  String get checklist => 'Checklist';

  @override
  String get pass => 'Pass';

  @override
  String get warn => 'Warn';

  @override
  String get fail => 'Fail';

  @override
  String get photos => 'Photos';

  @override
  String get signature => 'Signature';

  @override
  String get clearSignature => 'Clear signature';

  @override
  String get comments => 'Comments';

  @override
  String get submitInspection => 'Submit Inspection';

  @override
  String get noInspectionsYet => 'No inspections yet';

  @override
  String get rejectionReason => 'Rejection reason';

  @override
  String get serviceRequest => 'Service request';

  @override
  String get openVehicle => 'Open vehicle';

  @override
  String get openWorkOrder => 'Open work order';

  @override
  String get approve => 'Approve';

  @override
  String get reject => 'Reject';

  @override
  String get convertToWorkOrder => 'Convert to work order';

  @override
  String get workOrder => 'Work order';

  @override
  String get partsUsed => 'Parts used';

  @override
  String get openServiceRequest => 'Open service request';

  @override
  String get startWork => 'Start work';

  @override
  String get markCompleted => 'Mark completed';

  @override
  String get missingMaintenanceRequestCreate =>
      'Missing Maintenance.Request.Create';

  @override
  String get serviceRequestCreated => 'Service request created';

  @override
  String get missingMaintenanceWorkorderManage =>
      'Missing Maintenance.WorkOrder.Manage';

  @override
  String get workOrderCreated => 'Work order created';

  @override
  String get descriptionNeedsAtLeast10Characters =>
      'Description needs at least 10 characters';

  @override
  String get newServiceRequest => 'New service request';

  @override
  String get requestType => 'Request type';

  @override
  String get priority => 'Priority';

  @override
  String get description => 'Description';

  @override
  String get breakdownLocationOptional => 'Breakdown location (optional)';

  @override
  String get createRequest => 'Create request';

  @override
  String get newWorkOrder => 'New work order';

  @override
  String get maintenanceType => 'Maintenance type';

  @override
  String get serviceType => 'Service type';

  @override
  String get notesOptional => 'Notes (optional)';

  @override
  String get createWorkOrder => 'Create work order';

  @override
  String get request => 'Request';

  @override
  String get monthCost => 'Month cost';

  @override
  String requestsOpenPendingApproved(Object p0, Object p1, Object p2) {
    return 'Requests · Open $p0 · Pending $p1 · Approved $p2';
  }

  @override
  String workOrdersOpenInProgressDone(Object p0, Object p1, Object p2) {
    return 'Work orders · Open $p0 · In progress $p1 · Done $p2';
  }

  @override
  String get predictiveAlerts => 'Predictive alerts';

  @override
  String get upcomingServices => 'Upcoming services';

  @override
  String get recentWorkOrders => 'Recent work orders';

  @override
  String get searchRequests => 'Search requests…';

  @override
  String get noRequests => 'No requests';

  @override
  String loadMore(Object p0, Object p1) {
    return 'Load more ($p0/$p1)';
  }

  @override
  String get searchWorkOrders => 'Search work orders…';

  @override
  String get noWorkOrders => 'No work orders';

  @override
  String get searchSchedules => 'Search schedules…';

  @override
  String get noSchedules => 'No schedules';

  @override
  String get createWo => 'Create WO';

  @override
  String workOrderCreated2(Object p0) {
    return 'Work order #$p0 created';
  }

  @override
  String hello(Object p0) {
    return 'Hello, $p0';
  }

  @override
  String get thisFeatureIsComingSoon => 'This feature is coming soon.';

  @override
  String get markedAllAsRead => 'Marked all as read';

  @override
  String get markAllRead => 'Mark all read';

  @override
  String get system => 'System';

  @override
  String get noNotifications => 'No notifications';

  @override
  String get youAreAllCaughtUp => 'You are all caught up.';

  @override
  String get pushNeedsFirebaseConfigAddAndroid =>
      'Push needs Firebase config: add android/app/google-services.json for package com.sheikhgo.fleet, then rebuild. See android/app/GOOGLE_SERVICES.md.';

  @override
  String get googlePlayServicesIsRequiredFor =>
      'Google Play Services is required for push. Use an Android emulator with a Google Play system image (not AOSP/Google APIs-only), or a physical device, then retry in Settings.';

  @override
  String couldNotSetUpPushNotifications(Object p0) {
    return 'Could not set up push notifications ($p0). Try the Settings toggle again.';
  }

  @override
  String get tripDetail => 'Trip detail';

  @override
  String viewAlerts(Object p0) {
    return 'View $p0 alerts';
  }

  @override
  String get liveBoard => 'Live board';

  @override
  String get searchTripCustomerDriver => 'Search trip, customer, driver…';

  @override
  String get performanceScoreUnavailable => 'Performance score unavailable';

  @override
  String get myPerformance2 => 'My Performance';

  @override
  String get fleetRank => 'Fleet rank';

  @override
  String get safety => 'Safety';

  @override
  String get fuelEfficiency => 'Fuel efficiency';

  @override
  String get onTimeDelivery => 'On-time delivery';

  @override
  String get tripsInPeriod => 'Trips in period';

  @override
  String get overallScore => 'Overall score';

  @override
  String get personalInformation => 'Personal Information';

  @override
  String get detailsFromYourAuthenticatedAccount =>
      'Details from your authenticated account.';

  @override
  String get darkMode2 => 'Dark mode';

  @override
  String get openAppSettings => 'Open App Settings';

  @override
  String profileHeaderFor(Object p0, Object p1) {
    return 'Profile header for $p0$p1';
  }

  @override
  String get platformRole => 'Platform role';

  @override
  String get viewDetails => 'View details';

  @override
  String get activeOrganization => 'Active Organization';

  @override
  String organizationRole(Object p0) {
    return 'Organization role: $p0';
  }

  @override
  String get switchOrganization => 'Switch Organization';

  @override
  String get accountStatus => 'Account status';

  @override
  String get lastLogin => 'Last login';

  @override
  String get securityVerification => 'Security verification';

  @override
  String get accountOverview => 'Account Overview';

  @override
  String get accountPreferences => 'Account & Preferences';

  @override
  String get nameContactAndRoleDetails => 'Name, contact and role details';

  @override
  String get appSettings => 'App Settings';

  @override
  String get trackingSyncAndPreferences => 'Tracking, sync and preferences';

  @override
  String get rolesPermissionsAndDeviceSecurity =>
      'Roles, permissions and device security';

  @override
  String get alertsAndNotificationCenter => 'Alerts and notification center';

  @override
  String get languageAndAppearance => 'Language and Appearance';

  @override
  String get themeAndLanguage => 'Theme and language';

  @override
  String get checkInAndHistory => 'Check-in and history';

  @override
  String get fuelHistory => 'Fuel History';

  @override
  String get operations => 'Operations';

  @override
  String get supportAbout => 'Support & About';

  @override
  String get helpSupport => 'Help & Support';

  @override
  String get contactSupportOrReportIssue =>
      'Contact support or report an issue';

  @override
  String get howWeCollectAndUseYour => 'How we collect and use your data';

  @override
  String get appUsageTerms => 'App usage terms';

  @override
  String get lookForNewerAppVersion => 'Look for a newer app version';

  @override
  String environment(Object p0) {
    return 'Environment: $p0';
  }

  @override
  String get report => 'Report';

  @override
  String from(Object p0) {
    return 'From $p0';
  }

  @override
  String to(Object p0) {
    return 'To $p0';
  }

  @override
  String get runReport => 'Run report';

  @override
  String get noRowsForThisDateRange => 'No rows for this date range.';

  @override
  String get device => 'Device';

  @override
  String get findings => 'Findings';

  @override
  String get reRunChecks => 'Re-run checks';

  @override
  String get youAreOfflineEmailAndPhone =>
      'You are offline. Email and phone still open on your device; in-app sync help is available locally.';

  @override
  String get getHelp => 'Get help';

  @override
  String get contactSheikhgoSupportOrYourFleet =>
      'Contact SheikhGo support or your fleet administrator for account, fleet, or tracking issues.';

  @override
  String get contactSupport => 'Contact Support';

  @override
  String get callSupport => 'Call Support';

  @override
  String get reportProblem => 'Report a Problem';

  @override
  String get guides => 'Guides';

  @override
  String get gpsTrackingHelp => 'GPS & Tracking Help';

  @override
  String get gpsTracking => 'GPS & Tracking';

  @override
  String get offlineSyncHelp => 'Offline Sync Help';

  @override
  String get offlineSynchronization => 'Offline Synchronization';

  @override
  String get faqs => 'FAQs';

  @override
  String get legal => 'Legal';

  @override
  String couldNotOpenEmailAppFor(Object p0) {
    return 'Could not open email app for $p0';
  }

  @override
  String couldNotStartCallTo(Object p0) {
    return 'Could not start a call to $p0';
  }

  @override
  String get pushNotificationsTurnedOff => 'Push notifications turned off';

  @override
  String get pushNotificationsEnabled => 'Push notifications enabled';

  @override
  String get manageYourAccountAppAndTracking =>
      'Manage your account, app and tracking preferences.';

  @override
  String get quickSettings => 'Quick Settings';

  @override
  String get accountSecurity => 'Account & Security';

  @override
  String get updateYourAccountPassword => 'Update your account password';

  @override
  String get biometricLock2 => 'Biometric Lock';

  @override
  String get useFaceIdFingerprintToOpen =>
      'Use Face ID / fingerprint to open app';

  @override
  String get securityCenter => 'Security Center';

  @override
  String get deviceAppAndAccountSecurity => 'Device, app and account security';

  @override
  String get trackingSynchronization => 'Tracking & Synchronization';

  @override
  String get deviceConnectivity => 'Device Connectivity';

  @override
  String get synchronizationStatusAndDataQueue =>
      'Synchronization status and data queue';

  @override
  String get synced => 'Synced';

  @override
  String get failed => 'Failed';

  @override
  String lastSuccessfulSync(Object p0) {
    return 'Last successful sync: $p0';
  }

  @override
  String get locationGps => 'Location & GPS';

  @override
  String get tripsRoutesAndActivityHistory =>
      'Trips, routes and activity history';

  @override
  String get clockInClockOutAndWork => 'Clock in / clock out and work hours';

  @override
  String get supportInformation => 'Support & Information';

  @override
  String get getHelpContactSupportOrReport =>
      'Get help, contact support or report an issue';

  @override
  String get appUsageTermsAndUserResponsibilities =>
      'App usage terms and user responsibilities';

  @override
  String sheikhgoNexus(Object p0) {
    return '$p0 (SheikhGo Nexus)';
  }

  @override
  String get passwordChangedSuccessfully => 'Password changed successfully';

  @override
  String get currentPassword => 'Current Password';

  @override
  String get newPassword2 => 'New Password';

  @override
  String get confirmNewPassword => 'Confirm New Password';

  @override
  String get updatePassword2 => 'Update Password';

  @override
  String get updateRequired => 'Update Required';

  @override
  String versionIsRequiredToContinueUsing(Object p0) {
    return 'Version $p0 is required to continue using SheikhGo Tracking. Please update the app from your app store.';
  }

  @override
  String get updateNow => 'Update Now';

  @override
  String versionIsAvailable(Object p0) {
    return 'Version $p0 is available';
  }

  @override
  String get update => 'Update';

  @override
  String gross(Object p0) {
    return 'Gross $p0';
  }

  @override
  String get noActivityYet => 'No activity yet';

  @override
  String get reasonForRejection => 'Reason for rejection';

  @override
  String get acceptTrip => 'Accept trip';

  @override
  String get arrivedAtPickup => 'Arrived at pickup';

  @override
  String get startTrip => 'Start trip';

  @override
  String get completeTrip => 'Complete trip';

  @override
  String get pickup => 'Pickup';

  @override
  String get dropOff => 'Drop-off';

  @override
  String get rejectTrip => 'Reject trip';

  @override
  String get searchTrips => 'Search trips';

  @override
  String get mapNeedsLocation => 'Map needs a location';

  @override
  String get microphonePermissionIsNeededForVoice =>
      'Microphone permission is needed for voice commands.';

  @override
  String get speechRecognitionIsNotAvailableOn =>
      'Speech recognition is not available on this device.';

  @override
  String get sayOrTypeMessageFirst => 'Say or type a message first.';

  @override
  String get savedOfflineWillSyncWhenConnected =>
      'Saved offline — will sync when connected.';

  @override
  String get voiceCommands => 'Voice commands';

  @override
  String get preparingMicrophone => 'Preparing microphone…';

  @override
  String get speakInArabicEnglishOrGerman =>
      'Speak in Arabic, English, or German to send a dispatch message or alert. Uses on-device speech recognition when available.';

  @override
  String get recognitionLanguage => 'Recognition language';

  @override
  String get sendAs => 'Send as';

  @override
  String get auto => 'Auto';

  @override
  String get message => 'Message';

  @override
  String get transcript => 'Transcript';

  @override
  String get editBeforeSending => 'Edit before sending';

  @override
  String get clear => 'Clear';

  @override
  String status3(Object p0) {
    return 'Status: $p0';
  }

  @override
  String get languageUrdu => 'Urdu';

  @override
  String get gpsBacklogHint =>
      'Recorded while offline or while the server was busy. They upload automatically; you can also upload them now.';

  @override
  String get uploadNow => 'Upload now';

  @override
  String get sosSendTitle => 'إرسال نداء استغاثة؟';

  @override
  String get sosSendBody =>
      'سيتم تنبيه الإدارة ومديري الأسطول وأقرب فريق معتمد مع موقعك المباشر.';

  @override
  String get sosSend => 'إرسال استغاثة';

  @override
  String get sosTitle => 'استغاثة طارئة';

  @override
  String get sosIntro =>
      'اضغط فقط في حالة طوارئ حقيقية. تُرسل المساعدة تلقائيًا مع سرعتك ومسارك الأخير.';

  @override
  String get sosButton => 'SOS';

  @override
  String get sosCallDispatch => 'اتصل بالمرسل';

  @override
  String get sosTextDispatch => 'أرسل موقعي إلى المرسل';

  @override
  String get sosCallEmergency => 'اتصل بخدمات الطوارئ (112)';

  @override
  String get sosHelpOnTheWay => 'المساعدة في الطريق';

  @override
  String sosTeam(String name) {
    return 'الفريق: $name';
  }

  @override
  String sosEta(int minutes) {
    return 'الوصول المتوقع: ~$minutes دقيقة';
  }

  @override
  String get attendanceRequestCorrection => 'طلب تصحيح';

  @override
  String get attendanceCorrectionHint => 'صف التصحيح المطلوب';

  @override
  String get submit => 'إرسال';

  @override
  String get save => 'حفظ';

  @override
  String get attendanceCorrectionSubmitted => 'تم إرسال طلب التصحيح';

  @override
  String get attendanceToday => 'حضور اليوم';

  @override
  String get attendanceLocationVerified =>
      'تم التحقق من الموقع عند تسجيل الحضور';

  @override
  String get attendanceOverview => 'نظرة عامة';

  @override
  String get attendanceHistory => 'السجل';

  @override
  String attendanceCorrectTitle(String name) {
    return 'تصحيح · $name';
  }

  @override
  String get attendancePresent => 'حاضر';

  @override
  String get attendanceAbsent => 'غائب';

  @override
  String get attendanceLate => 'متأخر';

  @override
  String get attendanceNotes => 'ملاحظات';

  @override
  String get attendanceUpdated => 'تم تحديث الحضور';

  @override
  String get teamAttendance => 'حضور الفريق';

  @override
  String get attendanceNoDrivers => 'لا يوجد سائقون في هذا التاريخ';

  @override
  String get myTrips => 'رحلاتي';

  @override
  String get tripNotFound => 'الرحلة غير موجودة';

  @override
  String get tripDetails => 'تفاصيل الرحلة';

  @override
  String get tripAlreadyCompleted => 'هذه الرحلة مكتملة بالفعل.';

  @override
  String get tripNavigate => 'التنقل';

  @override
  String get relativeJustNow => 'الآن';

  @override
  String relativeMinutesAgo(int count) {
    return 'منذ $count دقيقة';
  }

  @override
  String relativeHoursAgo(int count) {
    return 'منذ $count ساعة';
  }

  @override
  String relativeDaysAgo(int count) {
    return 'منذ $count يوم';
  }

  @override
  String get settings => 'الإعدادات';

  @override
  String get account => 'الحساب';

  @override
  String get appearance => 'المظهر';

  @override
  String get security => 'الأمان';

  @override
  String get activity => 'النشاط';

  @override
  String get appSection => 'التطبيق';

  @override
  String get darkMode => 'الوضع الداكن';

  @override
  String get darkModeSubtitle => 'التبديل إلى المظهر الداكن';

  @override
  String get language => 'اللغة';

  @override
  String get languageSubtitle => 'لغة عرض التطبيق';

  @override
  String get languageEnglish => 'الإنجليزية';

  @override
  String get languageArabic => 'العربية';

  @override
  String get biometricLock => 'قفل بيومتري';

  @override
  String get biometricLockSubtitle =>
      'يتطلب Face ID / بصمة الإصبع لفتح التطبيق';

  @override
  String get biometricUnavailable =>
      'القياسات الحيوية غير متاحة على هذا الجهاز';

  @override
  String get biometricEnableFailed => 'تعذر تفعيل القفل البيومتري';

  @override
  String get unlockTitle => 'فتح شيخ جو للتتبع';

  @override
  String get unlockSubtitle => 'قم بالمصادقة للمتابعة';

  @override
  String get unlockAction => 'فتح';

  @override
  String get unlockSignOut => 'تسجيل الخروج';

  @override
  String get offlineQueue => 'المزامنة والاتصال';

  @override
  String get offlineQueueSubtitle => 'العناصر المعلقة والمزامنة والفاشلة';

  @override
  String get syncConnectivity => 'المزامنة والاتصال';

  @override
  String get syncConnectivitySubtitle => 'العناصر المعلقة والمزامنة والفاشلة';

  @override
  String syncPendingSubtitle(int count) {
    return '$count إجراء معلق';
  }

  @override
  String get notificationsSection => 'الإشعارات';

  @override
  String get securityPrivacy => 'الأمان والخصوصية';

  @override
  String get securityPermissions => 'الأمان والصلاحيات';

  @override
  String get securityPermissionsSubtitle => 'الأدوار والوصول لحسابك';

  @override
  String get securityPermissionsFootnote =>
      'تُمنح الصلاحيات بواسطة مسؤول شركتك. يفرض الخادم الصلاحيات على كل طلب.';

  @override
  String securityLevelHint(String level) {
    return 'مستوى الوصول: $level';
  }

  @override
  String get rolesSection => 'الأدوار';

  @override
  String get permissionCategories => 'فئات الصلاحيات';

  @override
  String get securityDiagnostics => 'تشخيصات الأمان';

  @override
  String get securityDiagnosticsSubtitle =>
      'الجذر، كسر الحماية، المحاكي، التثبيت';

  @override
  String get locationTracking => 'الموقع والتتبع';

  @override
  String get locationTrackingSubtitle => 'الصلاحيات والحالة وإرشادات البطارية';

  @override
  String get locationTrackingActive => 'التتبع المباشر نشط';

  @override
  String get locationTrackingIdle => 'التتبع غير نشط على هذا الجهاز';

  @override
  String get locationPermissions => 'الصلاحيات';

  @override
  String get locationWhenInUse => 'أثناء الاستخدام';

  @override
  String get locationAlways => 'دائماً (الخلفية)';

  @override
  String get locationServices => 'موقع الجهاز';

  @override
  String get onLabel => 'تشغيل';

  @override
  String get offLabel => 'إيقاف';

  @override
  String get openSystemSettings => 'فتح إعدادات النظام';

  @override
  String get trackingStatus => 'حالة التتبع';

  @override
  String get status => 'الحالة';

  @override
  String get active => 'نشط';

  @override
  String get inactive => 'غير نشط';

  @override
  String get lastUpdate => 'آخر تحديث';

  @override
  String get notAvailable => 'غير متاح';

  @override
  String get vehicleIdLabel => 'المركبة';

  @override
  String get queuedPoints => 'نقاط GPS في الانتظار';

  @override
  String get batteryGuidance => 'إرشادات البطارية';

  @override
  String get batteryGuidanceBody =>
      'أبقِ الموقع على دائماً أثناء العمل. تجنب توفير البطارية العدواني لـ SheikhGo. استخدم وضع الطاقة المنخفضة فقط عندما يؤكد الإرسال إمكانية إيقاف التتبع.';

  @override
  String get openLiveMap => 'فتح الخريطة المباشرة';

  @override
  String get trackingMandatoryHint =>
      'التتبع المباشر مطلوب للرحلات النشطة. تواصل مع الإرسال إذا احتجت لإيقاف تتبع الشركة.';

  @override
  String get stopTracking => 'إيقاف التتبع';

  @override
  String get profileAccount => 'الملف والحساب';

  @override
  String get appInformation => 'معلومات التطبيق';

  @override
  String get offlineBannerOffline => 'أنت غير متصل';

  @override
  String offlineBannerQueued(int count) {
    return '$count في الانتظار';
  }

  @override
  String offlineBannerGpsQueued(int count) {
    return '$count نقطة GPS بانتظار الرفع';
  }

  @override
  String offlineBannerPending(int count) {
    return '$count إجراء بانتظار المزامنة';
  }

  @override
  String get sync => 'مزامنة';

  @override
  String get syncNow => 'مزامنة الآن';

  @override
  String syncedItems(int count) {
    return 'تمت مزامنة $count عنصر';
  }

  @override
  String get online => 'متصل';

  @override
  String get offline => 'غير متصل';

  @override
  String get offlineOnlineHint => 'تتم مزامنة الإجراءات تلقائياً عند الاتصال';

  @override
  String get offlineOfflineHint => 'تُحفظ الإجراءات محلياً حتى يعود الاتصال';

  @override
  String pendingSection(int count) {
    return 'قيد الانتظار ($count)';
  }

  @override
  String get nothingPending => 'لا يوجد شيء بانتظار المزامنة.';

  @override
  String get conflictsSection => 'تعارضات (تحتاج مراجعة)';

  @override
  String get conflictsHint =>
      'رفضها الخادم بعد إعادة الاتصال. احذفها بعد التحقق من حالة النظام.';

  @override
  String get retry => 'إعادة المحاولة';

  @override
  String get retryAllFailed => 'إعادة محاولة الكل';

  @override
  String get retryStarted => 'بدأت إعادة المحاولة — تحقق من العناصر المتبقية';

  @override
  String get signOut => 'تسجيل الخروج';

  @override
  String get signOutConfirmTitle => 'تسجيل الخروج';

  @override
  String get signOutConfirmBody => 'هل أنت متأكد أنك تريد تسجيل الخروج؟';

  @override
  String get cancel => 'إلغاء';

  @override
  String environmentLabel(String env) {
    return 'البيئة: $env';
  }

  @override
  String get changePassword => 'تغيير كلمة المرور';

  @override
  String get pushNotifications => 'إشعارات الدفع';

  @override
  String get pushNotificationsOn => 'تنبيهات الرحلات ورسائل الإرسال';

  @override
  String get pushNotificationsOff => 'متوقف — لن تستلم تنبيهات الدفع';

  @override
  String get dismissWarning => 'تجاهل التحذير';

  @override
  String get securityStatus => 'تشخيصات الأمان';

  @override
  String get securityStatusSubtitle => 'الجذر، كسر الحماية، المحاكي، التثبيت';

  @override
  String get backgroundGps => 'الموقع والتتبع';

  @override
  String get backgroundGpsSubtitle => 'الصلاحيات والحالة وإرشادات البطارية';

  @override
  String get backgroundGpsStopped => 'تم إيقاف GPS في الخلفية';

  @override
  String get activityTimeline => 'الجدول الزمني للنشاط';

  @override
  String get activityTimelineSubtitle => 'عرض سجل الرحلات والحضور';

  @override
  String get attendance => 'الحضور';

  @override
  String get attendanceSubtitle => 'تسجيل الدخول / تسجيل الخروج';

  @override
  String get privacyPolicy => 'سياسة الخصوصية';

  @override
  String get termsOfService => 'شروط الخدمة';

  @override
  String get version => 'إصدار التطبيق';

  @override
  String get checkForUpdates => 'التحقق من التحديثات';

  @override
  String get openInBrowser => 'فتح في المتصفح';

  @override
  String get viewHostedVersion => 'عرض النسخة المستضافة';

  @override
  String legalEffectiveDate(String date) {
    return 'ساري من $date';
  }

  @override
  String get termsShort => 'الشروط';

  @override
  String get privacyShort => 'الخصوصية';

  @override
  String get clockedInSuccess => 'تم تسجيل الحضور بنجاح';

  @override
  String get clockedOutSuccess => 'تم تسجيل الانصراف بنجاح';

  @override
  String get noAttendanceRecords => 'لا توجد سجلات حضور';

  @override
  String get checkIn => 'تسجيل حضور';

  @override
  String get checkOut => 'تسجيل انصراف';

  @override
  String get checkInCaps => 'تسجيل حضور';

  @override
  String get checkOutCaps => 'تسجيل انصراف';

  @override
  String get checkedIn => 'تم الحضور';

  @override
  String get notCheckedIn => 'لم يتم الحضور';

  @override
  String get stopTrackingTitle => 'إيقاف GPS في الخلفية؟';

  @override
  String get stopTrackingBody =>
      'سيتوقف مشاركة الموقع المباشر مع الإرسال حتى تعيد التتبع.';

  @override
  String get stop => 'إيقاف';

  @override
  String get flLiveTrackingActive => 'Live tracking active';

  @override
  String get flLiveReconnecting => 'Live feed reconnecting';

  @override
  String flOnlineOfTotal(Object p0, Object p1) {
    return '$p0 of $p1 vehicles online';
  }

  @override
  String get flBadgeLive => 'LIVE';

  @override
  String get flBadgeSync => 'SYNC';

  @override
  String flCriticalAlertsNeedAttention(Object p0) {
    return '$p0 critical alerts need attention';
  }

  @override
  String get flSearchHint => 'Search plate, driver, company…';

  @override
  String flVehiclesCount(Object p0) {
    return 'VEHICLES · $p0';
  }

  @override
  String flVehiclesFiltered(Object p0, Object p1) {
    return 'VEHICLES · $p0 of $p1';
  }

  @override
  String flSortLabel(Object p0) {
    return 'Sort: $p0';
  }

  @override
  String get flSortTitle => 'Sort vehicles';

  @override
  String get flSortName => 'Name';

  @override
  String get flTrackLive => 'Track live';

  @override
  String get flDetails => 'Details';

  @override
  String flNotReportingSince(Object p0) {
    return 'Not reporting since $p0';
  }

  @override
  String get flNoTrackerInstalled => 'No GPS tracker installed';

  @override
  String get flAwaitingFirstFix =>
      'Tracker installed · waiting for first GPS fix';

  @override
  String get flNoGps => 'No GPS';

  @override
  String get flLastGps => 'Last GPS';

  @override
  String get flDeviceBattery => 'Device battery';

  @override
  String get flTodayDistance => 'Today · distance';

  @override
  String get flStops => 'Stops';

  @override
  String get flDriveTime => 'Drive time';

  @override
  String get flRouteHistory => 'Route history';

  @override
  String get flNoDriverPhone => 'No driver phone';

  @override
  String get flVehicleDetails => 'Vehicle details';

  @override
  String get flRecenter => 'Recenter on vehicle';

  @override
  String get flStale => 'Stale';

  @override
  String get flNotifications => 'Notifications';

  @override
  String flSynced(Object p0) {
    return 'synced $p0';
  }

  @override
  String get flOfflineHint => 'No live position — showing last known location';

  @override
  String get flNoPositionYet => 'No position yet for this vehicle';

  @override
  String get flView => 'View';

  @override
  String get ncTitle => 'مركز الإشعارات';

  @override
  String get ncToday => 'اليوم';

  @override
  String get ncEarlier => 'سابقًا';

  @override
  String ncIgnition(Object p0) {
    return 'الإشعال $p0';
  }

  @override
  String ncEventsGrouped(Object p0, Object p1) {
    return '$p0 أحداث مجمعة · $p1';
  }

  @override
  String ncAlertsBanner(int p0) {
    String _temp0 = intl.Intl.pluralLogic(
      p0,
      locale: localeName,
      other: '$p0 تنبيهات تحتاج إلى انتباه',
      one: 'تنبيه واحد يحتاج إلى انتباه',
    );
    return '$_temp0';
  }

  @override
  String get ncAlertsBannerBody => 'قم بتأكيدها في التنبيهات لإيقاف التصعيد.';

  @override
  String get ncViewAlerts => 'عرض التنبيهات';

  @override
  String get ncCritical => 'حرج';

  @override
  String get ncWarning => 'تحذير';

  @override
  String get ncNothingInFilter => 'لا يوجد شيء لهذا الفلتر';

  @override
  String get onboardingSkip => 'Skip';

  @override
  String get otpCodeSent => 'Verification code sent';

  @override
  String get otpTitle => 'Verification Code';

  @override
  String get otpEnterCodeSentTo => 'Enter the 6-digit code sent to';

  @override
  String get otpVerified => 'Verified';

  @override
  String get otpVerifyContinue => 'Verify & Continue';

  @override
  String get otpNoCode => 'Didn\'t receive the code? ';

  @override
  String otpResendIn(int seconds) {
    return 'Resend in ${seconds}s';
  }

  @override
  String get otpResendCode => 'Resend Code';

  @override
  String get otpEncrypted => 'End-to-end encrypted verification';

  @override
  String get fuelNoReadings => 'No fuel readings yet.';

  @override
  String get fuelNoRefills => 'No refueling events detected.';

  @override
  String get fuelCurrentLevel => 'Current Fuel Level';

  @override
  String get fuelNoData => 'No fuel data available.';

  @override
  String get dashQuickFleetFilter => 'Quick fleet filter';

  @override
  String dashActivePercent(Object percent) {
    return '$percent% active';
  }

  @override
  String get earnWeekendBonusTitle => 'Weekend VIP chauffeur bonus';

  @override
  String earnWeekendTripsOf(Object target) {
    return ' / $target weekend trips';
  }

  @override
  String get payoutConfirmTitle => 'Confirm Payout';

  @override
  String payoutConfirmBody(String amount, String bank, String iban) {
    return 'Transfer PKR $amount to $bank?\nAccount: $iban\n\nProcessing fee: PKR 0.00 (Free)';
  }

  @override
  String get confirm => 'Confirm';

  @override
  String payoutDone(String amount, String bank) {
    return 'PKR $amount transferred to $bank';
  }

  @override
  String payoutFailed(String error) {
    return 'Payout failed: $error';
  }

  @override
  String get payoutTitle => 'Instant Payout';

  @override
  String get payoutRaastNetwork => 'SBP RAAST NETWORK';

  @override
  String get payoutWalletTitle => 'Instant Wallet Payout';

  @override
  String get payoutWalletBody =>
      'Direct settlement to your registered bank account with instant ledger clearance.';

  @override
  String get payoutAvailable => 'Available for Instant Withdrawal';

  @override
  String payoutDailyCap(String amount) {
    return 'Daily Cap: PKR $amount';
  }

  @override
  String get payoutTransferAmount => 'Transfer Amount';

  @override
  String get payoutTransferTo => 'Transfer To';

  @override
  String get payoutManageBanks => 'Manage Banks';

  @override
  String get payoutLedgerSummary => 'Payout Ledger Summary';

  @override
  String get payoutNetCredited => 'Net Credited Amount';

  @override
  String get payoutEscrowNote =>
      'Guaranteed by SheikhGo Fleet Escrow under Commercial Transport Directive';

  @override
  String cargoSynced(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: 'Synced $count offline updates',
      one: 'Synced 1 offline update',
    );
    return '$_temp0';
  }

  @override
  String cargoSyncFailed(String error) {
    return 'Unable to sync offline updates: $error';
  }

  @override
  String get cargoIssuesTitle => 'Offline updates needing attention';

  @override
  String cargoReadQueueFailed(String error) {
    return 'Unable to read offline updates: $error';
  }

  @override
  String get cargoAppTitle => 'CargoClear ERP';

  @override
  String cargoPendingOffline(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count pending offline updates',
      one: '1 pending offline update',
    );
    return '$_temp0';
  }

  @override
  String get cargoQueuedTapToSync => 'Queued in Hive — tap to sync';

  @override
  String cargoNeedsAttention(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count offline updates need attention',
      one: '1 offline update needs attention',
    );
    return '$_temp0';
  }

  @override
  String get cargoQueueFailed => 'Offline queue could not be processed';

  @override
  String get cargoNoShipments => 'No shipments available.';

  @override
  String get cargoDetailLoadFailed => 'Unable to load shipment details.';

  @override
  String get cargoOrigin => 'Origin';

  @override
  String cargoRouteSummary(
      String mode, String origin, String destination, String reference) {
    return '$mode · $origin → $destination\nRef: $reference';
  }

  @override
  String get cargoUpdateStatusTitle => 'Update Status (Offline-Ready)';

  @override
  String get cargoSubmitUpdate => 'Submit Update';

  @override
  String get cargoTrackingTimeline => 'Tracking Timeline';

  @override
  String get safetyTitle => 'Safety & Fatigue';

  @override
  String get safetyExecIndex => 'EXECUTIVE SAFETY INDEX';

  @override
  String safetyOverall(Object score) {
    return 'Overall performance $score';
  }

  @override
  String get safetyPartialData => 'Partial telematics data for this period.';

  @override
  String get safetyNotOnShift =>
      'Not on shift. Clock in from Attendance to track duty hours.';

  @override
  String get safetyHoursToday => 'Hours on shift today';

  @override
  String get safetyCameraTitle => 'Camera fatigue monitor';

  @override
  String get safetyCameraBody =>
      'Prototype. Watches eye closure while parked or on a trip and raises a check with dispatch.';

  @override
  String get safetyDispatchWaiting =>
      'Dispatch is waiting for your acknowledgement. Tap to respond.';

  @override
  String historyPdfFailed(String error) {
    return 'Could not build the PDF: $error';
  }

  @override
  String get historyShareTripLink => 'Share trip link';

  @override
  String get historyTripReportPdfMenu => 'Trip report (PDF)';

  @override
  String get historyTripReportPdf => 'Trip report PDF';

  @override
  String playbackSpeedLimit(String kmh) {
    return 'Limit $kmh';
  }

  @override
  String get gaQueuedSubmitted => 'Queued offline theft report(s) submitted.';

  @override
  String get gaMarkedAuthorized =>
      'Marked as authorized. No further escalation.';

  @override
  String get gaConfirmFailed => 'Could not confirm. Please try again.';

  @override
  String get gaArmingFailed => 'Could not update vehicle arming state.';

  @override
  String gaEmergencyContactsTitle(String plate) {
    return 'Emergency Contacts · $plate';
  }

  @override
  String get gaNoContacts => 'No emergency contacts added yet.';

  @override
  String get gaIncludeVoiceCall => 'Include automated voice call on escalation';

  @override
  String get gaAddContact => 'Add Contact';

  @override
  String get gaPrefsTitle => 'Guardian Alert Preferences & Consent';

  @override
  String get gaSmsAlerts => 'SMS alerts';

  @override
  String get gaWhatsAppAlerts => 'WhatsApp alerts';

  @override
  String get gaVoiceConsent => 'Automated security voice call consent';

  @override
  String get gaVoiceConsentBody =>
      'Required to receive automated interactive voice calls on Critical alerts.';

  @override
  String get gaPrefsSaved => 'Guardian alert preferences saved.';

  @override
  String get gaSavePrefs => 'Save Preferences';

  @override
  String get gaReportStolenTitle => 'Report vehicle stolen?';

  @override
  String gaReportStolenBody(String plate) {
    return 'This opens an emergency theft incident for $plate. The security centre and your emergency contacts will be notified.\n\nContact the police. Do not try to follow or stop the thieves yourself.';
  }

  @override
  String get gaReportStolen => 'Report stolen';

  @override
  String gaTheftOpened(String plate) {
    return 'Theft incident opened for $plate.';
  }

  @override
  String gaTheftQueuedOffline(String plate) {
    return 'No network: theft report for $plate queued offline and will submit automatically.';
  }

  @override
  String get gaTitle => 'Guardian AI';

  @override
  String gaQueuedCount(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count theft reports queued offline',
      one: '1 theft report queued offline',
    );
    return '$_temp0';
  }

  @override
  String get gaPullToRetry => 'Pull down to retry submission now.';

  @override
  String get gaNoActiveAlerts => 'No active security alerts.';

  @override
  String gaAlertPlateRisk(String plate, Object score) {
    return '$plate · Risk $score/100';
  }

  @override
  String get gaThisWasMe => 'This was me';

  @override
  String get gaContacts => 'Contacts';

  @override
  String get gaReportStolenButton => 'REPORT VEHICLE STOLEN';

  @override
  String get drvAvgScore => 'متوسط النقاط';

  @override
  String get drvNoScore => 'بلا نقاط';

  @override
  String drvSuspendedAssigned(Object p0, Object p1) {
    return '$p0 موقوف لكنه لا يزال مخصصًا لـ $p1';
  }

  @override
  String get drvReassignHint => 'أعد تعيين المركبة لسائق نشط';

  @override
  String drvLicencesExpired(Object p0) {
    return '$p0 رخص منتهية';
  }

  @override
  String drvLicencesExpiring(Object p0) {
    return '$p0 رخص تنتهي قريبًا';
  }

  @override
  String drvPendingVerification(Object p0) {
    return '$p0 بانتظار التحقق';
  }

  @override
  String drvTopDriver(Object p0) {
    return 'أفضل سائق: $p0';
  }

  @override
  String get drvNoVehicle => 'بلا مركبة';

  @override
  String get drvGpsOffline => 'GPS غير متصل';

  @override
  String get drvTotalDrivers => 'إجمالي السائقين';

  @override
  String get drvViolations => 'مخالفات مفتوحة';

  @override
  String get alAcknowledged => 'تم الإقرار';

  @override
  String get ratingExcellent => 'Excellent';

  @override
  String get ratingFair => 'Fair';

  @override
  String get ratingPoor => 'Poor';

  @override
  String get drivingAnomalies => 'Driving anomalies';

  @override
  String get anomalySpeedDrop => 'Sudden speed drop';

  @override
  String get anomalyOffRoute => 'Off route';

  @override
  String get anomalyNightArea => 'Night driving in a new area';

  @override
  String get anomalyOther => 'Unusual driving';

  @override
  String get anomaliesToReview => 'To review';

  @override
  String get markReviewed => 'Mark as reviewed';

  @override
  String get reviewed => 'Reviewed';

  @override
  String get noAnomalies => 'No driving anomalies';

  @override
  String get noAnomaliesHint =>
      'Sudden speed drops, off-route driving and unusual night trips show up here.';

  @override
  String get sosAlertsTitle => 'SOS alerts';

  @override
  String get sosNeedsHelp => 'Needs help';

  @override
  String get noOpenSos => 'No open SOS';

  @override
  String get noOpenSosHint => 'When a driver presses SOS, it shows here.';

  @override
  String get noResolvedSos => 'No resolved SOS yet';

  @override
  String get sosFromTrackers => 'SOS button on trackers';

  @override
  String sosResponder(Object p0) {
    return 'Responder: $p0';
  }

  @override
  String get sosNoLocation => 'No location was sent';

  @override
  String get sosResolveConfirm =>
      'Resolve this SOS only when the driver is safe.';

  @override
  String get sosMarkedResolved => 'SOS resolved';

  @override
  String get clientLinkTitle => 'Customer tracking link';

  @override
  String get clientLinkHint =>
      'The customer can follow this trip live without signing in.';

  @override
  String get clientLinkValidFor => 'Valid for';

  @override
  String clientLinkHours(Object p0) {
    return '$p0 hours';
  }

  @override
  String get clientLinkCreate => 'Create link';

  @override
  String get clientLinkCreateNew => 'Create a new link';

  @override
  String get clientLinkReplaces => 'A new link stops the old one.';

  @override
  String get clientLinkCopy => 'Copy';

  @override
  String get clientLinkShare => 'Share';

  @override
  String get clientLinkCopied => 'Link copied';

  @override
  String get clientLinkStop => 'Stop link';

  @override
  String get clientLinkStopConfirm =>
      'The customer will no longer be able to open this link.';

  @override
  String get clientLinkStopped => 'Link stopped';

  @override
  String get clientLinkCannotShow =>
      'This link can\'t be shown again. Create a new one.';

  @override
  String clientLinkShareText(Object p0) {
    return 'Track your trip live: $p0';
  }

  @override
  String get mediaAccessOff =>
      'Camera or photo access is off for this app. Turn it on in Settings.';

  @override
  String get receiptPhoto => 'Receipt photo';

  @override
  String get cannotLoadImage => 'Couldn\'t load the image';

  @override
  String get couldNotOpenMaps => 'Couldn\'t open the map';
}
