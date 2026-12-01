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
}
