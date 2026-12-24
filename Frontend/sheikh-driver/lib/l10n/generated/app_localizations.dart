import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:flutter/widgets.dart';
import 'package:flutter_localizations/flutter_localizations.dart';
import 'package:intl/intl.dart' as intl;

import 'app_localizations_ar.dart';
import 'app_localizations_en.dart';
import 'app_localizations_ur.dart';

// ignore_for_file: type=lint

/// Callers can lookup localized strings with an instance of AppLocalizations
/// returned by `AppLocalizations.of(context)`.
///
/// Applications need to include `AppLocalizations.delegate()` in their app's
/// `localizationDelegates` list, and the locales they support in the app's
/// `supportedLocales` list. For example:
///
/// ```dart
/// import 'generated/app_localizations.dart';
///
/// return MaterialApp(
///   localizationsDelegates: AppLocalizations.localizationsDelegates,
///   supportedLocales: AppLocalizations.supportedLocales,
///   home: MyApplicationHome(),
/// );
/// ```
///
/// ## Update pubspec.yaml
///
/// Please make sure to update your pubspec.yaml to include the following
/// packages:
///
/// ```yaml
/// dependencies:
///   # Internationalization support.
///   flutter_localizations:
///     sdk: flutter
///   intl: any # Use the pinned version from flutter_localizations
///
///   # Rest of dependencies
/// ```
///
/// ## iOS Applications
///
/// iOS applications define key application metadata, including supported
/// locales, in an Info.plist file that is built into the application bundle.
/// To configure the locales supported by your app, you’ll need to edit this
/// file.
///
/// First, open your project’s ios/Runner.xcworkspace Xcode workspace file.
/// Then, in the Project Navigator, open the Info.plist file under the Runner
/// project’s Runner folder.
///
/// Next, select the Information Property List item, select Add Item from the
/// Editor menu, then select Localizations from the pop-up menu.
///
/// Select and expand the newly-created Localizations item then, for each
/// locale your application supports, add a new item and select the locale
/// you wish to add from the pop-up menu in the Value field. This list should
/// be consistent with the languages listed in the AppLocalizations.supportedLocales
/// property.
abstract class AppLocalizations {
  AppLocalizations(String locale)
      : localeName = intl.Intl.canonicalizedLocale(locale.toString());

  final String localeName;

  static AppLocalizations of(BuildContext context) {
    return Localizations.of<AppLocalizations>(context, AppLocalizations)!;
  }

  static const LocalizationsDelegate<AppLocalizations> delegate =
      _AppLocalizationsDelegate();

  /// A list of this localizations delegate along with the default localizations
  /// delegates.
  ///
  /// Returns a list of localizations delegates containing this delegate along with
  /// GlobalMaterialLocalizations.delegate, GlobalCupertinoLocalizations.delegate,
  /// and GlobalWidgetsLocalizations.delegate.
  ///
  /// Additional delegates can be added by appending to this list in
  /// MaterialApp. This list does not have to be used at all if a custom list
  /// of delegates is preferred or required.
  static const List<LocalizationsDelegate<dynamic>> localizationsDelegates =
      <LocalizationsDelegate<dynamic>>[
    delegate,
    GlobalMaterialLocalizations.delegate,
    GlobalCupertinoLocalizations.delegate,
    GlobalWidgetsLocalizations.delegate,
  ];

  /// A list of this localizations delegate's supported locales.
  static const List<Locale> supportedLocales = <Locale>[
    Locale('ar'),
    Locale('en'),
    Locale('ur')
  ];

  /// No description provided for @appTitle.
  ///
  /// In en, this message translates to:
  /// **'SheikhGo Tracking'**
  String get appTitle;

  /// No description provided for @pageNotFoundTitle.
  ///
  /// In en, this message translates to:
  /// **'Page not found'**
  String get pageNotFoundTitle;

  /// No description provided for @pageNotFoundBody.
  ///
  /// In en, this message translates to:
  /// **'This page does not exist or is no longer available.'**
  String get pageNotFoundBody;

  /// No description provided for @goToDashboard.
  ///
  /// In en, this message translates to:
  /// **'Go to dashboard'**
  String get goToDashboard;

  /// No description provided for @owHome.
  ///
  /// In en, this message translates to:
  /// **'Home'**
  String get owHome;

  /// No description provided for @owMenu.
  ///
  /// In en, this message translates to:
  /// **'Menu'**
  String get owMenu;

  /// No description provided for @owSeeAll.
  ///
  /// In en, this message translates to:
  /// **'See all {count}'**
  String owSeeAll(String count);

  /// No description provided for @owNeedsYou.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 thing needs you} other{{label} things need you}}'**
  String owNeedsYou(int count, String label);

  /// No description provided for @owChooseCompany.
  ///
  /// In en, this message translates to:
  /// **'Choose a company to see what needs you'**
  String get owChooseCompany;

  /// No description provided for @owCouldNotCheck.
  ///
  /// In en, this message translates to:
  /// **'Could not check: {what}'**
  String owCouldNotCheck(String what);

  /// No description provided for @owSourceSos.
  ///
  /// In en, this message translates to:
  /// **'SOS'**
  String get owSourceSos;

  /// No description provided for @owSourceAlerts.
  ///
  /// In en, this message translates to:
  /// **'alerts'**
  String get owSourceAlerts;

  /// No description provided for @owSourceSecurity.
  ///
  /// In en, this message translates to:
  /// **'security'**
  String get owSourceSecurity;

  /// No description provided for @owSourceVehicles.
  ///
  /// In en, this message translates to:
  /// **'vehicles'**
  String get owSourceVehicles;

  /// No description provided for @owSourceService.
  ///
  /// In en, this message translates to:
  /// **'service'**
  String get owSourceService;

  /// No description provided for @owSourcePapers.
  ///
  /// In en, this message translates to:
  /// **'papers'**
  String get owSourcePapers;

  /// No description provided for @owAskAi.
  ///
  /// In en, this message translates to:
  /// **'Ask AI'**
  String get owAskAi;

  /// No description provided for @owMoving.
  ///
  /// In en, this message translates to:
  /// **'Moving'**
  String get owMoving;

  /// No description provided for @owParked.
  ///
  /// In en, this message translates to:
  /// **'Parked'**
  String get owParked;

  /// No description provided for @owNoSignal.
  ///
  /// In en, this message translates to:
  /// **'No signal'**
  String get owNoSignal;

  /// No description provided for @owAll.
  ///
  /// In en, this message translates to:
  /// **'All'**
  String get owAll;

  /// No description provided for @owNoTracker.
  ///
  /// In en, this message translates to:
  /// **'No tracker'**
  String get owNoTracker;

  /// No description provided for @owNeverSent.
  ///
  /// In en, this message translates to:
  /// **'Never sent a signal'**
  String get owNeverSent;

  /// No description provided for @owJustNow.
  ///
  /// In en, this message translates to:
  /// **'just now'**
  String get owJustNow;

  /// No description provided for @owEngineOnStanding.
  ///
  /// In en, this message translates to:
  /// **'Engine on, standing'**
  String get owEngineOnStanding;

  /// No description provided for @owPressedSosState.
  ///
  /// In en, this message translates to:
  /// **'Pressed SOS'**
  String get owPressedSosState;

  /// No description provided for @owPlateOrDriver.
  ///
  /// In en, this message translates to:
  /// **'Plate or driver'**
  String get owPlateOrDriver;

  /// No description provided for @owMap.
  ///
  /// In en, this message translates to:
  /// **'Map'**
  String get owMap;

  /// No description provided for @owFindVehicle.
  ///
  /// In en, this message translates to:
  /// **'Find a vehicle'**
  String get owFindVehicle;

  /// No description provided for @owNoVehicleHere.
  ///
  /// In en, this message translates to:
  /// **'No vehicle here.'**
  String get owNoVehicleHere;

  /// No description provided for @owNoDriver.
  ///
  /// In en, this message translates to:
  /// **'No driver'**
  String get owNoDriver;

  /// No description provided for @owFilters.
  ///
  /// In en, this message translates to:
  /// **'Filters'**
  String get owFilters;

  /// No description provided for @owOpen.
  ///
  /// In en, this message translates to:
  /// **'Open'**
  String get owOpen;

  /// No description provided for @owFollowLive.
  ///
  /// In en, this message translates to:
  /// **'Follow live'**
  String get owFollowLive;

  /// No description provided for @owPastTrips.
  ///
  /// In en, this message translates to:
  /// **'Past trips'**
  String get owPastTrips;

  /// No description provided for @owMoreDetails.
  ///
  /// In en, this message translates to:
  /// **'More details'**
  String get owMoreDetails;

  /// No description provided for @owDriver.
  ///
  /// In en, this message translates to:
  /// **'Driver'**
  String get owDriver;

  /// No description provided for @owEngine.
  ///
  /// In en, this message translates to:
  /// **'Engine'**
  String get owEngine;

  /// No description provided for @owOn.
  ///
  /// In en, this message translates to:
  /// **'On'**
  String get owOn;

  /// No description provided for @owOff.
  ///
  /// In en, this message translates to:
  /// **'Off'**
  String get owOff;

  /// No description provided for @owNotReported.
  ///
  /// In en, this message translates to:
  /// **'Not reported'**
  String get owNotReported;

  /// No description provided for @owLastKnown.
  ///
  /// In en, this message translates to:
  /// **'{value}, last known'**
  String owLastKnown(String value);

  /// No description provided for @owTrackerBattery.
  ///
  /// In en, this message translates to:
  /// **'Tracker battery'**
  String get owTrackerBattery;

  /// No description provided for @owNextService.
  ///
  /// In en, this message translates to:
  /// **'Next service'**
  String get owNextService;

  /// No description provided for @owNotSet.
  ///
  /// In en, this message translates to:
  /// **'Not set'**
  String get owNotSet;

  /// No description provided for @owPapers.
  ///
  /// In en, this message translates to:
  /// **'Papers'**
  String get owPapers;

  /// No description provided for @owPaperEnded.
  ///
  /// In en, this message translates to:
  /// **'{name} is out of date'**
  String owPaperEnded(String name);

  /// No description provided for @owPapersInDate.
  ///
  /// In en, this message translates to:
  /// **'All in date'**
  String get owPapersInDate;

  /// No description provided for @owLockStopEngine.
  ///
  /// In en, this message translates to:
  /// **'Lock, stop engine'**
  String get owLockStopEngine;

  /// No description provided for @owToDo.
  ///
  /// In en, this message translates to:
  /// **'To do'**
  String get owToDo;

  /// No description provided for @owDone.
  ///
  /// In en, this message translates to:
  /// **'Done'**
  String get owDone;

  /// No description provided for @owSosButton.
  ///
  /// In en, this message translates to:
  /// **'SOS button pressed'**
  String get owSosButton;

  /// No description provided for @owPowerCut.
  ///
  /// In en, this message translates to:
  /// **'Tracker power was cut'**
  String get owPowerCut;

  /// No description provided for @owTow.
  ///
  /// In en, this message translates to:
  /// **'The vehicle is being towed'**
  String get owTow;

  /// No description provided for @owUrgentAlert.
  ///
  /// In en, this message translates to:
  /// **'Urgent alert'**
  String get owUrgentAlert;

  /// No description provided for @owPossibleTheft.
  ///
  /// In en, this message translates to:
  /// **'Possible theft'**
  String get owPossibleTheft;

  /// No description provided for @owNoSignalFor.
  ///
  /// In en, this message translates to:
  /// **'No signal for {time}'**
  String owNoSignalFor(String time);

  /// No description provided for @owVehiclesNoSignal.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 vehicle has no signal} other{{count} vehicles have no signal}}'**
  String owVehiclesNoSignal(int count);

  /// No description provided for @owTooFastPlain.
  ///
  /// In en, this message translates to:
  /// **'Too fast'**
  String get owTooFastPlain;

  /// No description provided for @owHardBraking.
  ///
  /// In en, this message translates to:
  /// **'Hard braking'**
  String get owHardBraking;

  /// No description provided for @owHardAcceleration.
  ///
  /// In en, this message translates to:
  /// **'Hard acceleration'**
  String get owHardAcceleration;

  /// No description provided for @owLeftZonePlain.
  ///
  /// In en, this message translates to:
  /// **'Left its zone'**
  String get owLeftZonePlain;

  /// No description provided for @owZoneAlert.
  ///
  /// In en, this message translates to:
  /// **'Zone alert'**
  String get owZoneAlert;

  /// No description provided for @owLowBattery.
  ///
  /// In en, this message translates to:
  /// **'Tracker battery is low'**
  String get owLowBattery;

  /// No description provided for @owVehicleAlert.
  ///
  /// In en, this message translates to:
  /// **'Vehicle alert'**
  String get owVehicleAlert;

  /// No description provided for @owServiceLate.
  ///
  /// In en, this message translates to:
  /// **'Service is late'**
  String get owServiceLate;

  /// No description provided for @owServicesLate.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 service is late} other{{count} services are late}}'**
  String owServicesLate(int count);

  /// No description provided for @owPapersEnded.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 paper is out of date} other{{count} papers are out of date}}'**
  String owPapersEnded(int count);

  /// No description provided for @owPapersEndSoon.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 paper ends soon} other{{count} papers end soon}}'**
  String owPapersEndSoon(int count);

  /// No description provided for @owToday.
  ///
  /// In en, this message translates to:
  /// **'today'**
  String get owToday;

  /// No description provided for @owCallName.
  ///
  /// In en, this message translates to:
  /// **'Call {name}'**
  String owCallName(String name);

  /// No description provided for @owCallDriver.
  ///
  /// In en, this message translates to:
  /// **'Call driver'**
  String get owCallDriver;

  /// No description provided for @owCall.
  ///
  /// In en, this message translates to:
  /// **'Call'**
  String get owCall;

  /// No description provided for @owSeeOnMap.
  ///
  /// In en, this message translates to:
  /// **'See on map'**
  String get owSeeOnMap;

  /// No description provided for @owSeeList.
  ///
  /// In en, this message translates to:
  /// **'See list'**
  String get owSeeList;

  /// No description provided for @owSeeService.
  ///
  /// In en, this message translates to:
  /// **'See service'**
  String get owSeeService;

  /// No description provided for @owSeePapers.
  ///
  /// In en, this message translates to:
  /// **'See papers'**
  String get owSeePapers;

  /// No description provided for @owSeeVehicle.
  ///
  /// In en, this message translates to:
  /// **'See vehicle'**
  String get owSeeVehicle;

  /// No description provided for @owSeeTimes.
  ///
  /// In en, this message translates to:
  /// **'See times'**
  String get owSeeTimes;

  /// No description provided for @owOpenSecurity.
  ///
  /// In en, this message translates to:
  /// **'Open security'**
  String get owOpenSecurity;

  /// No description provided for @owMarkedDone.
  ///
  /// In en, this message translates to:
  /// **'Marked as done'**
  String get owMarkedDone;

  /// No description provided for @owCouldNotSave.
  ///
  /// In en, this message translates to:
  /// **'Could not save. Try again.'**
  String get owCouldNotSave;

  /// No description provided for @owSosOverQuestion.
  ///
  /// In en, this message translates to:
  /// **'Is this SOS over?'**
  String get owSosOverQuestion;

  /// No description provided for @owSortedQuestion.
  ///
  /// In en, this message translates to:
  /// **'Is this sorted out?'**
  String get owSortedQuestion;

  /// No description provided for @owMovesToDone.
  ///
  /// In en, this message translates to:
  /// **'It will move to Done for everyone in your company.'**
  String get owMovesToDone;

  /// No description provided for @owYesDone.
  ///
  /// In en, this message translates to:
  /// **'Yes, done'**
  String get owYesDone;

  /// No description provided for @owNotYet.
  ///
  /// In en, this message translates to:
  /// **'Not yet'**
  String get owNotYet;

  /// No description provided for @owNothingToDo.
  ///
  /// In en, this message translates to:
  /// **'Nothing to do'**
  String get owNothingToDo;

  /// No description provided for @owNothingHereYet.
  ///
  /// In en, this message translates to:
  /// **'Nothing here yet'**
  String get owNothingHereYet;

  /// No description provided for @owClosesItself.
  ///
  /// In en, this message translates to:
  /// **'Closes by itself when the signal returns'**
  String get owClosesItself;

  /// No description provided for @owAllSosCalls.
  ///
  /// In en, this message translates to:
  /// **'All SOS calls'**
  String get owAllSosCalls;

  /// No description provided for @owDrivingEvents.
  ///
  /// In en, this message translates to:
  /// **'Driving events'**
  String get owDrivingEvents;

  /// No description provided for @owShowingOnly.
  ///
  /// In en, this message translates to:
  /// **'Showing only {name}'**
  String owShowingOnly(String name);

  /// No description provided for @owShowAll.
  ///
  /// In en, this message translates to:
  /// **'Show all'**
  String get owShowAll;

  /// No description provided for @owOnTrip.
  ///
  /// In en, this message translates to:
  /// **'On a trip'**
  String get owOnTrip;

  /// No description provided for @owOnDuty.
  ///
  /// In en, this message translates to:
  /// **'On duty'**
  String get owOnDuty;

  /// No description provided for @owOffDuty.
  ///
  /// In en, this message translates to:
  /// **'Off duty'**
  String get owOffDuty;

  /// No description provided for @owOnLeave.
  ///
  /// In en, this message translates to:
  /// **'On leave'**
  String get owOnLeave;

  /// No description provided for @owSuspended.
  ///
  /// In en, this message translates to:
  /// **'Suspended'**
  String get owSuspended;

  /// No description provided for @owNotActive.
  ///
  /// In en, this message translates to:
  /// **'Not active'**
  String get owNotActive;

  /// No description provided for @owNoVehicle.
  ///
  /// In en, this message translates to:
  /// **'No vehicle'**
  String get owNoVehicle;

  /// No description provided for @owAdd.
  ///
  /// In en, this message translates to:
  /// **'Add'**
  String get owAdd;

  /// No description provided for @owNameOrPlate.
  ///
  /// In en, this message translates to:
  /// **'Name or plate'**
  String get owNameOrPlate;

  /// No description provided for @owLicenceEnded.
  ///
  /// In en, this message translates to:
  /// **'Licence is out of date'**
  String get owLicenceEnded;

  /// No description provided for @owLicenceEndsSoon.
  ///
  /// In en, this message translates to:
  /// **'Licence ends soon'**
  String get owLicenceEndsSoon;

  /// No description provided for @owSuspendedHasVehicle.
  ///
  /// In en, this message translates to:
  /// **'Suspended, but still has {plate}'**
  String owSuspendedHasVehicle(String plate);

  /// No description provided for @owNotVerified.
  ///
  /// In en, this message translates to:
  /// **'Not verified yet'**
  String get owNotVerified;

  /// No description provided for @owNoDriversYet.
  ///
  /// In en, this message translates to:
  /// **'No drivers yet'**
  String get owNoDriversYet;

  /// No description provided for @owNoDriverHere.
  ///
  /// In en, this message translates to:
  /// **'No driver here.'**
  String get owNoDriverHere;

  /// No description provided for @owSosCheckFailed.
  ///
  /// In en, this message translates to:
  /// **'Could not check SOS'**
  String get owSosCheckFailed;

  /// No description provided for @owSafetyScore.
  ///
  /// In en, this message translates to:
  /// **'Safety score'**
  String get owSafetyScore;

  /// No description provided for @owNoPhone.
  ///
  /// In en, this message translates to:
  /// **'No phone number'**
  String get owNoPhone;

  /// No description provided for @owCouldNotCall.
  ///
  /// In en, this message translates to:
  /// **'Could not open the phone app'**
  String get owCouldNotCall;

  /// No description provided for @owWork.
  ///
  /// In en, this message translates to:
  /// **'Work'**
  String get owWork;

  /// No description provided for @owMoneyPapers.
  ///
  /// In en, this message translates to:
  /// **'Money and papers'**
  String get owMoneyPapers;

  /// No description provided for @owYou.
  ///
  /// In en, this message translates to:
  /// **'You'**
  String get owYou;

  /// No description provided for @owTripsBookings.
  ///
  /// In en, this message translates to:
  /// **'Trips and bookings'**
  String get owTripsBookings;

  /// No description provided for @owWhoDrivesWhat.
  ///
  /// In en, this message translates to:
  /// **'Who drives what'**
  String get owWhoDrivesWhat;

  /// No description provided for @owServiceRepair.
  ///
  /// In en, this message translates to:
  /// **'Service and repair'**
  String get owServiceRepair;

  /// No description provided for @owZonesParking.
  ///
  /// In en, this message translates to:
  /// **'Zones and parking'**
  String get owZonesParking;

  /// No description provided for @owLockTheft.
  ///
  /// In en, this message translates to:
  /// **'Lock and theft'**
  String get owLockTheft;

  /// No description provided for @owFuel.
  ///
  /// In en, this message translates to:
  /// **'Fuel'**
  String get owFuel;

  /// No description provided for @owEarningsPay.
  ///
  /// In en, this message translates to:
  /// **'Earnings and driver pay'**
  String get owEarningsPay;

  /// No description provided for @owReports.
  ///
  /// In en, this message translates to:
  /// **'Reports'**
  String get owReports;

  /// No description provided for @owNotifications.
  ///
  /// In en, this message translates to:
  /// **'Notifications'**
  String get owNotifications;

  /// No description provided for @owProfileSettings.
  ///
  /// In en, this message translates to:
  /// **'Profile and settings'**
  String get owProfileSettings;

  /// No description provided for @owHelp.
  ///
  /// In en, this message translates to:
  /// **'Help'**
  String get owHelp;

  /// No description provided for @owRecentActivity.
  ///
  /// In en, this message translates to:
  /// **'Recent activity'**
  String get owRecentActivity;

  /// No description provided for @owCouldNotLoad.
  ///
  /// In en, this message translates to:
  /// **'Could not load'**
  String get owCouldNotLoad;

  /// No description provided for @owTryAgain.
  ///
  /// In en, this message translates to:
  /// **'Try again'**
  String get owTryAgain;

  /// No description provided for @owBack.
  ///
  /// In en, this message translates to:
  /// **'Back'**
  String get owBack;

  /// No description provided for @owClear.
  ///
  /// In en, this message translates to:
  /// **'Clear'**
  String get owClear;

  /// No description provided for @owClose.
  ///
  /// In en, this message translates to:
  /// **'Close'**
  String get owClose;

  /// No description provided for @owToDoCount.
  ///
  /// In en, this message translates to:
  /// **'{count} to do'**
  String owToDoCount(String count);

  /// No description provided for @owVehicleGone.
  ///
  /// In en, this message translates to:
  /// **'This vehicle is not in your list'**
  String get owVehicleGone;

  /// No description provided for @owDueToday.
  ///
  /// In en, this message translates to:
  /// **'Due today'**
  String get owDueToday;

  /// No description provided for @owTamper.
  ///
  /// In en, this message translates to:
  /// **'The tracker was tampered with'**
  String get owTamper;

  /// No description provided for @owNotArrived.
  ///
  /// In en, this message translates to:
  /// **'Did not arrive on time'**
  String get owNotArrived;

  /// No description provided for @owStayedTooLong.
  ///
  /// In en, this message translates to:
  /// **'Stayed too long'**
  String get owStayedTooLong;

  /// No description provided for @owEngineOnInZone.
  ///
  /// In en, this message translates to:
  /// **'Engine on while standing'**
  String get owEngineOnInZone;

  /// No description provided for @owMovingAgo.
  ///
  /// In en, this message translates to:
  /// **'Moving, {time}'**
  String owMovingAgo(String time);

  /// No description provided for @owVehicleName.
  ///
  /// In en, this message translates to:
  /// **'Vehicle'**
  String get owVehicleName;

  /// No description provided for @owFollowNeedsTracker.
  ///
  /// In en, this message translates to:
  /// **'To follow it live, this vehicle needs a tracker'**
  String get owFollowNeedsTracker;

  /// No description provided for @owFollowNeedsSignal.
  ///
  /// In en, this message translates to:
  /// **'You can follow it live once the tracker sends a signal'**
  String get owFollowNeedsSignal;

  /// No description provided for @owNotAllChecked.
  ///
  /// In en, this message translates to:
  /// **'Could not check everything'**
  String get owNotAllChecked;

  /// No description provided for @owPickCompany.
  ///
  /// In en, this message translates to:
  /// **'Choose company'**
  String get owPickCompany;

  /// No description provided for @owAllCompanies.
  ///
  /// In en, this message translates to:
  /// **'All companies'**
  String get owAllCompanies;

  /// No description provided for @owVehiclesNotLoaded.
  ///
  /// In en, this message translates to:
  /// **'Could not load the vehicles'**
  String get owVehiclesNotLoaded;

  /// No description provided for @owNoVehiclesYet.
  ///
  /// In en, this message translates to:
  /// **'No vehicles yet'**
  String get owNoVehiclesYet;

  /// No description provided for @owMapOfVehicles.
  ///
  /// In en, this message translates to:
  /// **'Map with your vehicles'**
  String get owMapOfVehicles;

  /// No description provided for @owSearchAll.
  ///
  /// In en, this message translates to:
  /// **'Find a vehicle, driver or trip'**
  String get owSearchAll;

  /// No description provided for @owBookings.
  ///
  /// In en, this message translates to:
  /// **'Bookings'**
  String get owBookings;

  /// No description provided for @owZones.
  ///
  /// In en, this message translates to:
  /// **'Zones'**
  String get owZones;

  /// No description provided for @owParking.
  ///
  /// In en, this message translates to:
  /// **'Parking'**
  String get owParking;

  /// No description provided for @owTheftProtection.
  ///
  /// In en, this message translates to:
  /// **'Theft protection'**
  String get owTheftProtection;

  /// No description provided for @owAlertsByKind.
  ///
  /// In en, this message translates to:
  /// **'Alerts by kind'**
  String get owAlertsByKind;

  /// No description provided for @owEarnings.
  ///
  /// In en, this message translates to:
  /// **'Earnings'**
  String get owEarnings;

  /// No description provided for @owDriverPay.
  ///
  /// In en, this message translates to:
  /// **'Driver pay'**
  String get owDriverPay;

  /// No description provided for @owAllReports.
  ///
  /// In en, this message translates to:
  /// **'All reports'**
  String get owAllReports;

  /// No description provided for @owKmDriven.
  ///
  /// In en, this message translates to:
  /// **'Kilometres driven'**
  String get owKmDriven;

  /// No description provided for @owProfile.
  ///
  /// In en, this message translates to:
  /// **'Profile'**
  String get owProfile;

  /// No description provided for @owSettings.
  ///
  /// In en, this message translates to:
  /// **'Settings'**
  String get owSettings;

  /// No description provided for @owSettingsSub.
  ///
  /// In en, this message translates to:
  /// **'Language, dark mode, sign out'**
  String get owSettingsSub;

  /// No description provided for @owAlerts.
  ///
  /// In en, this message translates to:
  /// **'Alerts'**
  String get owAlerts;

  /// No description provided for @owMoreAlerts.
  ///
  /// In en, this message translates to:
  /// **'There are more alerts than these'**
  String get owMoreAlerts;

  /// No description provided for @owChoose.
  ///
  /// In en, this message translates to:
  /// **'Choose'**
  String get owChoose;

  /// No description provided for @owShowingSome.
  ///
  /// In en, this message translates to:
  /// **'Showing only some alerts'**
  String get owShowingSome;

  /// No description provided for @owTypeTow.
  ///
  /// In en, this message translates to:
  /// **'Towing'**
  String get owTypeTow;

  /// No description provided for @owTypePowerCut.
  ///
  /// In en, this message translates to:
  /// **'Power cut'**
  String get owTypePowerCut;

  /// No description provided for @owTypeLowBattery.
  ///
  /// In en, this message translates to:
  /// **'Low battery'**
  String get owTypeLowBattery;

  /// No description provided for @owAlsoToday.
  ///
  /// In en, this message translates to:
  /// **'Also today'**
  String get owAlsoToday;

  /// No description provided for @owLicenceEndedOrSoon.
  ///
  /// In en, this message translates to:
  /// **'Licence ended or ends soon'**
  String get owLicenceEndedOrSoon;

  /// No description provided for @owChooseCompanyDrivers.
  ///
  /// In en, this message translates to:
  /// **'Choose a company to see its drivers'**
  String get owChooseCompanyDrivers;

  /// No description provided for @owChooseCompanyButton.
  ///
  /// In en, this message translates to:
  /// **'Choose company'**
  String get owChooseCompanyButton;

  /// No description provided for @owVehicles.
  ///
  /// In en, this message translates to:
  /// **'Vehicles'**
  String get owVehicles;

  /// No description provided for @owTrackerSignal.
  ///
  /// In en, this message translates to:
  /// **'Tracker signal'**
  String get owTrackerSignal;

  /// No description provided for @owGood.
  ///
  /// In en, this message translates to:
  /// **'Good'**
  String get owGood;

  /// No description provided for @owWeak.
  ///
  /// In en, this message translates to:
  /// **'Weak'**
  String get owWeak;

  /// No description provided for @owHasDriver.
  ///
  /// In en, this message translates to:
  /// **'Has a driver'**
  String get owHasDriver;

  /// No description provided for @owHasAlert.
  ///
  /// In en, this message translates to:
  /// **'Has an alert'**
  String get owHasAlert;

  /// No description provided for @owNoAlert.
  ///
  /// In en, this message translates to:
  /// **'No alert'**
  String get owNoAlert;

  /// No description provided for @owNotOnMap.
  ///
  /// In en, this message translates to:
  /// **'Not on the map, its place is not known'**
  String get owNotOnMap;

  /// No description provided for @owMoreTypePlate.
  ///
  /// In en, this message translates to:
  /// **'{count} more. Type a plate or driver.'**
  String owMoreTypePlate(int count);

  /// No description provided for @owSearch.
  ///
  /// In en, this message translates to:
  /// **'Search'**
  String get owSearch;

  /// No description provided for @owSecondsAgo.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 second ago} other{{count} seconds ago}}'**
  String owSecondsAgo(int count);

  /// No description provided for @owMinutesAgo.
  ///
  /// In en, this message translates to:
  /// **'{count} min ago'**
  String owMinutesAgo(int count);

  /// No description provided for @owHoursAgo.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 hour ago} other{{count} hours ago}}'**
  String owHoursAgo(int count);

  /// No description provided for @owDaysAgo.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 day ago} other{{count} days ago}}'**
  String owDaysAgo(int count);

  /// No description provided for @owSpanMinutes.
  ///
  /// In en, this message translates to:
  /// **'{count} min'**
  String owSpanMinutes(int count);

  /// No description provided for @owSpanHours.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 hour} other{{count} hours}}'**
  String owSpanHours(int count);

  /// No description provided for @owSpanDays.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 day} other{{count} days}}'**
  String owSpanDays(int count);

  /// No description provided for @owSpeed.
  ///
  /// In en, this message translates to:
  /// **'{speed} km/⁠h'**
  String owSpeed(String speed);

  /// No description provided for @owInKm.
  ///
  /// In en, this message translates to:
  /// **'In {km} km'**
  String owInKm(String km);

  /// No description provided for @owLateByKm.
  ///
  /// In en, this message translates to:
  /// **'Late by {km} km'**
  String owLateByKm(String km);

  /// No description provided for @owInDays.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{In 1 day} other{In {count} days}}'**
  String owInDays(int count);

  /// No description provided for @owDaysLate.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 day late} other{{count} days late}}'**
  String owDaysLate(int count);

  /// No description provided for @owTooFast.
  ///
  /// In en, this message translates to:
  /// **'Too fast: {speed} km/⁠h'**
  String owTooFast(String speed);

  /// No description provided for @owLimit.
  ///
  /// In en, this message translates to:
  /// **'limit {speed}'**
  String owLimit(String speed);

  /// No description provided for @owTitleTimes.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{{title}} other{{title}, {count} times}}'**
  String owTitleTimes(int count, String title);

  /// No description provided for @owPaperEndsIn.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =0{{name} ends today} =1{{name} ends in 1 day} other{{name} ends in {count} days}}'**
  String owPaperEndsIn(int count, String name);

  /// No description provided for @owEngineTimes.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{Engine on or off, 1 time} other{Engine on and off, {count} times}}'**
  String owEngineTimes(int count);

  /// No description provided for @owNeverReported.
  ///
  /// In en, this message translates to:
  /// **'No tracker, or nothing sent yet'**
  String get owNeverReported;

  /// No description provided for @owAllWell.
  ///
  /// In en, this message translates to:
  /// **'Nothing needs you now'**
  String get owAllWell;

  /// No description provided for @owTypeTrackerAlarm.
  ///
  /// In en, this message translates to:
  /// **'Tracker alarm'**
  String get owTypeTrackerAlarm;

  /// No description provided for @owTypeFuel.
  ///
  /// In en, this message translates to:
  /// **'Fuel may have been taken'**
  String get owTypeFuel;

  /// No description provided for @owTypeEngineFault.
  ///
  /// In en, this message translates to:
  /// **'Engine fault'**
  String get owTypeEngineFault;

  /// No description provided for @owTypeIdling.
  ///
  /// In en, this message translates to:
  /// **'Engine on, standing too long'**
  String get owTypeIdling;

  /// No description provided for @owTypeService.
  ///
  /// In en, this message translates to:
  /// **'Service is due'**
  String get owTypeService;

  /// No description provided for @owUndo.
  ///
  /// In en, this message translates to:
  /// **'Undo'**
  String get owUndo;

  /// No description provided for @owNoSignalSince.
  ///
  /// In en, this message translates to:
  /// **'No signal {time}'**
  String owNoSignalSince(String time);

  /// No description provided for @owList.
  ///
  /// In en, this message translates to:
  /// **'List'**
  String get owList;

  /// No description provided for @owLeftZone.
  ///
  /// In en, this message translates to:
  /// **'Left {zone}'**
  String owLeftZone(String zone);

  /// No description provided for @owPressedSos.
  ///
  /// In en, this message translates to:
  /// **'{name} pressed SOS'**
  String owPressedSos(String name);

  /// No description provided for @owLastSeenAt.
  ///
  /// In en, this message translates to:
  /// **'Last seen at {place}'**
  String owLastSeenAt(String place);

  /// No description provided for @statusStarted.
  ///
  /// In en, this message translates to:
  /// **'Started'**
  String get statusStarted;

  /// No description provided for @statusCancelled.
  ///
  /// In en, this message translates to:
  /// **'Cancelled'**
  String get statusCancelled;

  /// No description provided for @statusEnRoute.
  ///
  /// In en, this message translates to:
  /// **'En route'**
  String get statusEnRoute;

  /// No description provided for @statusPendingApproval.
  ///
  /// In en, this message translates to:
  /// **'Pending approval'**
  String get statusPendingApproval;

  /// No description provided for @statusRejected.
  ///
  /// In en, this message translates to:
  /// **'Rejected'**
  String get statusRejected;

  /// No description provided for @statusConverted.
  ///
  /// In en, this message translates to:
  /// **'Converted'**
  String get statusConverted;

  /// No description provided for @statusDraft.
  ///
  /// In en, this message translates to:
  /// **'Draft'**
  String get statusDraft;

  /// No description provided for @statusInProgress.
  ///
  /// In en, this message translates to:
  /// **'In progress'**
  String get statusInProgress;

  /// No description provided for @statusWaitingForParts.
  ///
  /// In en, this message translates to:
  /// **'Waiting for parts'**
  String get statusWaitingForParts;

  /// No description provided for @statusClosed.
  ///
  /// In en, this message translates to:
  /// **'Closed'**
  String get statusClosed;

  /// No description provided for @statusCorrective.
  ///
  /// In en, this message translates to:
  /// **'Corrective'**
  String get statusCorrective;

  /// No description provided for @statusPreventive.
  ///
  /// In en, this message translates to:
  /// **'Preventive'**
  String get statusPreventive;

  /// No description provided for @statusLow.
  ///
  /// In en, this message translates to:
  /// **'Low'**
  String get statusLow;

  /// No description provided for @statusMedium.
  ///
  /// In en, this message translates to:
  /// **'Medium'**
  String get statusMedium;

  /// No description provided for @statusHigh.
  ///
  /// In en, this message translates to:
  /// **'High'**
  String get statusHigh;

  /// No description provided for @statusTransmission.
  ///
  /// In en, this message translates to:
  /// **'Transmission'**
  String get statusTransmission;

  /// No description provided for @statusBrake.
  ///
  /// In en, this message translates to:
  /// **'Brake'**
  String get statusBrake;

  /// No description provided for @statusTire.
  ///
  /// In en, this message translates to:
  /// **'Tire'**
  String get statusTire;

  /// No description provided for @statusElectrical.
  ///
  /// In en, this message translates to:
  /// **'Electrical'**
  String get statusElectrical;

  /// No description provided for @statusAc.
  ///
  /// In en, this message translates to:
  /// **'AC'**
  String get statusAc;

  /// No description provided for @statusBodyDamage.
  ///
  /// In en, this message translates to:
  /// **'Body damage'**
  String get statusBodyDamage;

  /// No description provided for @statusOilChange.
  ///
  /// In en, this message translates to:
  /// **'Oil change'**
  String get statusOilChange;

  /// No description provided for @statusOther.
  ///
  /// In en, this message translates to:
  /// **'Other'**
  String get statusOther;

  /// No description provided for @statusPetrol.
  ///
  /// In en, this message translates to:
  /// **'Petrol'**
  String get statusPetrol;

  /// No description provided for @statusDiesel.
  ///
  /// In en, this message translates to:
  /// **'Diesel'**
  String get statusDiesel;

  /// No description provided for @statusCng.
  ///
  /// In en, this message translates to:
  /// **'CNG'**
  String get statusCng;

  /// No description provided for @statusGeneral.
  ///
  /// In en, this message translates to:
  /// **'General'**
  String get statusGeneral;

  /// No description provided for @statusDepot.
  ///
  /// In en, this message translates to:
  /// **'Depot'**
  String get statusDepot;

  /// No description provided for @statusCustomerSite.
  ///
  /// In en, this message translates to:
  /// **'Customer site'**
  String get statusCustomerSite;

  /// No description provided for @statusAccepted.
  ///
  /// In en, this message translates to:
  /// **'Accepted'**
  String get statusAccepted;

  /// No description provided for @statusArrived.
  ///
  /// In en, this message translates to:
  /// **'Arrived'**
  String get statusArrived;

  /// No description provided for @statusOnboard.
  ///
  /// In en, this message translates to:
  /// **'Onboard'**
  String get statusOnboard;

  /// No description provided for @ownerTracking.
  ///
  /// In en, this message translates to:
  /// **'Owner tracking'**
  String get ownerTracking;

  /// No description provided for @fleetOperations.
  ///
  /// In en, this message translates to:
  /// **'Fleet operations'**
  String get fleetOperations;

  /// No description provided for @sessionExpired2.
  ///
  /// In en, this message translates to:
  /// **'Session Expired'**
  String get sessionExpired2;

  /// No description provided for @accessRestricted.
  ///
  /// In en, this message translates to:
  /// **'Access Restricted'**
  String get accessRestricted;

  /// No description provided for @workOrders.
  ///
  /// In en, this message translates to:
  /// **'Work orders'**
  String get workOrders;

  /// No description provided for @user.
  ///
  /// In en, this message translates to:
  /// **'User'**
  String get user;

  /// No description provided for @allShapes.
  ///
  /// In en, this message translates to:
  /// **'All shapes'**
  String get allShapes;

  /// No description provided for @anyStatus.
  ///
  /// In en, this message translates to:
  /// **'Any status'**
  String get anyStatus;

  /// No description provided for @noVehiclesFound2.
  ///
  /// In en, this message translates to:
  /// **'No Vehicles Found'**
  String get noVehiclesFound2;

  /// No description provided for @accessRestricted2.
  ///
  /// In en, this message translates to:
  /// **'Access restricted'**
  String get accessRestricted2;

  /// No description provided for @liveTracking.
  ///
  /// In en, this message translates to:
  /// **'Live tracking'**
  String get liveTracking;

  /// No description provided for @open.
  ///
  /// In en, this message translates to:
  /// **'Open'**
  String get open;

  /// No description provided for @event.
  ///
  /// In en, this message translates to:
  /// **'Event'**
  String get event;

  /// No description provided for @area.
  ///
  /// In en, this message translates to:
  /// **'Area'**
  String get area;

  /// No description provided for @heading.
  ///
  /// In en, this message translates to:
  /// **'Heading'**
  String get heading;

  /// No description provided for @resolving.
  ///
  /// In en, this message translates to:
  /// **'Resolving…'**
  String get resolving;

  /// No description provided for @pleaseTryAgain.
  ///
  /// In en, this message translates to:
  /// **'Please try again.'**
  String get pleaseTryAgain;

  /// No description provided for @critical2.
  ///
  /// In en, this message translates to:
  /// **'Critical'**
  String get critical2;

  /// No description provided for @warning2.
  ///
  /// In en, this message translates to:
  /// **'Warning'**
  String get warning2;

  /// No description provided for @info2.
  ///
  /// In en, this message translates to:
  /// **'Info'**
  String get info2;

  /// No description provided for @upcoming.
  ///
  /// In en, this message translates to:
  /// **'Upcoming'**
  String get upcoming;

  /// No description provided for @inProgress.
  ///
  /// In en, this message translates to:
  /// **'In Progress'**
  String get inProgress;

  /// No description provided for @wos.
  ///
  /// In en, this message translates to:
  /// **'WOs'**
  String get wos;

  /// No description provided for @expiredDocs.
  ///
  /// In en, this message translates to:
  /// **'Expired docs'**
  String get expiredDocs;

  /// No description provided for @due7d.
  ///
  /// In en, this message translates to:
  /// **'Due 7d'**
  String get due7d;

  /// No description provided for @goodMorning.
  ///
  /// In en, this message translates to:
  /// **'Good Morning'**
  String get goodMorning;

  /// No description provided for @goodAfternoon.
  ///
  /// In en, this message translates to:
  /// **'Good Afternoon'**
  String get goodAfternoon;

  /// No description provided for @goodEvening.
  ///
  /// In en, this message translates to:
  /// **'Good Evening'**
  String get goodEvening;

  /// No description provided for @vehicle2.
  ///
  /// In en, this message translates to:
  /// **'Vehicle: '**
  String get vehicle2;

  /// No description provided for @tow.
  ///
  /// In en, this message translates to:
  /// **'Tow'**
  String get tow;

  /// No description provided for @powerCut.
  ///
  /// In en, this message translates to:
  /// **'Power cut'**
  String get powerCut;

  /// No description provided for @lowBattery.
  ///
  /// In en, this message translates to:
  /// **'Low battery'**
  String get lowBattery;

  /// No description provided for @consumed.
  ///
  /// In en, this message translates to:
  /// **'Consumed'**
  String get consumed;

  /// No description provided for @dashboard.
  ///
  /// In en, this message translates to:
  /// **'Dashboard'**
  String get dashboard;

  /// No description provided for @stopDuration.
  ///
  /// In en, this message translates to:
  /// **'Stop duration'**
  String get stopDuration;

  /// No description provided for @accuracy.
  ///
  /// In en, this message translates to:
  /// **'Accuracy'**
  String get accuracy;

  /// No description provided for @geofence2.
  ///
  /// In en, this message translates to:
  /// **'Geofence'**
  String get geofence2;

  /// No description provided for @parked.
  ///
  /// In en, this message translates to:
  /// **'Parked'**
  String get parked;

  /// No description provided for @good.
  ///
  /// In en, this message translates to:
  /// **'Good'**
  String get good;

  /// No description provided for @weak.
  ///
  /// In en, this message translates to:
  /// **'Weak'**
  String get weak;

  /// No description provided for @withAlerts.
  ///
  /// In en, this message translates to:
  /// **'With alerts'**
  String get withAlerts;

  /// No description provided for @noAlerts2.
  ///
  /// In en, this message translates to:
  /// **'No alerts'**
  String get noAlerts2;

  /// No description provided for @last6h.
  ///
  /// In en, this message translates to:
  /// **'Last 6h'**
  String get last6h;

  /// No description provided for @custom.
  ///
  /// In en, this message translates to:
  /// **'Custom'**
  String get custom;

  /// No description provided for @monitoringPrototype.
  ///
  /// In en, this message translates to:
  /// **'Monitoring (prototype)'**
  String get monitoringPrototype;

  /// No description provided for @cameraUnavailable.
  ///
  /// In en, this message translates to:
  /// **'Camera unavailable: {p0}'**
  String cameraUnavailable(Object p0);

  /// No description provided for @licenseExpired.
  ///
  /// In en, this message translates to:
  /// **'License expired'**
  String get licenseExpired;

  /// No description provided for @licenseExpiring.
  ///
  /// In en, this message translates to:
  /// **'License expiring'**
  String get licenseExpiring;

  /// No description provided for @searchNameOrPhone.
  ///
  /// In en, this message translates to:
  /// **'Search name or phone…'**
  String get searchNameOrPhone;

  /// No description provided for @searchNamePlateOrDriver.
  ///
  /// In en, this message translates to:
  /// **'Search name, plate, or driver…'**
  String get searchNamePlateOrDriver;

  /// No description provided for @driver4.
  ///
  /// In en, this message translates to:
  /// **'Driver #{p0}'**
  String driver4(Object p0);

  /// No description provided for @newCheck.
  ///
  /// In en, this message translates to:
  /// **'New check'**
  String get newCheck;

  /// No description provided for @company3.
  ///
  /// In en, this message translates to:
  /// **'Company #{p0}'**
  String company3(Object p0);

  /// No description provided for @needsAttention.
  ///
  /// In en, this message translates to:
  /// **'Needs attention'**
  String get needsAttention;

  /// No description provided for @activeNow.
  ///
  /// In en, this message translates to:
  /// **'Active now'**
  String get activeNow;

  /// No description provided for @mfaRequired.
  ///
  /// In en, this message translates to:
  /// **'MFA required'**
  String get mfaRequired;

  /// No description provided for @passwordExpired.
  ///
  /// In en, this message translates to:
  /// **'Password expired'**
  String get passwordExpired;

  /// No description provided for @assignedVehicle.
  ///
  /// In en, this message translates to:
  /// **'Assigned vehicle'**
  String get assignedVehicle;

  /// No description provided for @weekly.
  ///
  /// In en, this message translates to:
  /// **'Weekly'**
  String get weekly;

  /// No description provided for @monthly.
  ///
  /// In en, this message translates to:
  /// **'Monthly'**
  String get monthly;

  /// No description provided for @yearly.
  ///
  /// In en, this message translates to:
  /// **'Yearly'**
  String get yearly;

  /// No description provided for @rectangle.
  ///
  /// In en, this message translates to:
  /// **'Rectangle'**
  String get rectangle;

  /// No description provided for @outsideStale.
  ///
  /// In en, this message translates to:
  /// **'Outside · stale'**
  String get outsideStale;

  /// No description provided for @cost.
  ///
  /// In en, this message translates to:
  /// **'Cost'**
  String get cost;

  /// No description provided for @refills.
  ///
  /// In en, this message translates to:
  /// **'Refills'**
  String get refills;

  /// No description provided for @efficiency2.
  ///
  /// In en, this message translates to:
  /// **'Efficiency'**
  String get efficiency2;

  /// No description provided for @lastSeen2.
  ///
  /// In en, this message translates to:
  /// **'Last seen'**
  String get lastSeen2;

  /// No description provided for @battery.
  ///
  /// In en, this message translates to:
  /// **'Battery'**
  String get battery;

  /// No description provided for @gsmSignal.
  ///
  /// In en, this message translates to:
  /// **'GSM signal'**
  String get gsmSignal;

  /// No description provided for @odometer.
  ///
  /// In en, this message translates to:
  /// **'Odometer'**
  String get odometer;

  /// No description provided for @serviceSchedule.
  ///
  /// In en, this message translates to:
  /// **'Service schedule'**
  String get serviceSchedule;

  /// No description provided for @fromDate.
  ///
  /// In en, this message translates to:
  /// **'From date'**
  String get fromDate;

  /// No description provided for @fromTime.
  ///
  /// In en, this message translates to:
  /// **'From time'**
  String get fromTime;

  /// No description provided for @toDate.
  ///
  /// In en, this message translates to:
  /// **'To date'**
  String get toDate;

  /// No description provided for @toTime.
  ///
  /// In en, this message translates to:
  /// **'To time'**
  String get toTime;

  /// No description provided for @avgSpeed.
  ///
  /// In en, this message translates to:
  /// **'Avg speed'**
  String get avgSpeed;

  /// No description provided for @maxSpeed.
  ///
  /// In en, this message translates to:
  /// **'Max speed'**
  String get maxSpeed;

  /// No description provided for @engine.
  ///
  /// In en, this message translates to:
  /// **'Engine'**
  String get engine;

  /// No description provided for @overspeed.
  ///
  /// In en, this message translates to:
  /// **'Overspeed'**
  String get overspeed;

  /// No description provided for @harshBrake.
  ///
  /// In en, this message translates to:
  /// **'Harsh brake'**
  String get harshBrake;

  /// No description provided for @harshAccel.
  ///
  /// In en, this message translates to:
  /// **'Harsh accel'**
  String get harshAccel;

  /// No description provided for @end.
  ///
  /// In en, this message translates to:
  /// **'End'**
  String get end;

  /// No description provided for @from2.
  ///
  /// In en, this message translates to:
  /// **'From'**
  String get from2;

  /// No description provided for @to2.
  ///
  /// In en, this message translates to:
  /// **'To'**
  String get to2;

  /// No description provided for @time.
  ///
  /// In en, this message translates to:
  /// **'Time'**
  String get time;

  /// No description provided for @currentSpeed.
  ///
  /// In en, this message translates to:
  /// **'Current speed'**
  String get currentSpeed;

  /// No description provided for @playRate.
  ///
  /// In en, this message translates to:
  /// **'Play rate'**
  String get playRate;

  /// No description provided for @maxKmH2.
  ///
  /// In en, this message translates to:
  /// **'Max {p0} km/h'**
  String maxKmH2(Object p0);

  /// No description provided for @addressUnavailable.
  ///
  /// In en, this message translates to:
  /// **'Address unavailable'**
  String get addressUnavailable;

  /// No description provided for @navigateStillWorksFromAddress.
  ///
  /// In en, this message translates to:
  /// **'Navigate still works from the address.'**
  String get navigateStillWorksFromAddress;

  /// No description provided for @moreThan99UnreadNotifications.
  ///
  /// In en, this message translates to:
  /// **'More than 99 unread notifications'**
  String get moreThan99UnreadNotifications;

  /// No description provided for @couldNotCompleteRequestPleaseCheck.
  ///
  /// In en, this message translates to:
  /// **'Could not complete the request. Please check your connection and try again.'**
  String get couldNotCompleteRequestPleaseCheck;

  /// No description provided for @granted.
  ///
  /// In en, this message translates to:
  /// **'Granted'**
  String get granted;

  /// No description provided for @denied.
  ///
  /// In en, this message translates to:
  /// **'Denied'**
  String get denied;

  /// No description provided for @blocked.
  ///
  /// In en, this message translates to:
  /// **'Blocked'**
  String get blocked;

  /// No description provided for @restricted.
  ///
  /// In en, this message translates to:
  /// **'Restricted'**
  String get restricted;

  /// No description provided for @limited.
  ///
  /// In en, this message translates to:
  /// **'Limited'**
  String get limited;

  /// No description provided for @company2.
  ///
  /// In en, this message translates to:
  /// **'Company'**
  String get company2;

  /// No description provided for @whyIsMyLocationShared.
  ///
  /// In en, this message translates to:
  /// **'Why is my location shared?'**
  String get whyIsMyLocationShared;

  /// No description provided for @gpsPointsAreSharedWithYour.
  ///
  /// In en, this message translates to:
  /// **'GPS points are shared with your organization for operations and safety while you are on duty or on an active trip. You can review tracking status under Location & GPS in Settings.'**
  String get gpsPointsAreSharedWithYour;

  /// No description provided for @whatHappensWhenIAmOffline.
  ///
  /// In en, this message translates to:
  /// **'What happens when I am offline?'**
  String get whatHappensWhenIAmOffline;

  /// No description provided for @attendanceFuelTripsInspectionsAndDocuments.
  ///
  /// In en, this message translates to:
  /// **'Attendance, fuel, trips, inspections, and documents can be queued offline and sync when you reconnect. Failed items appear under Offline Sync with retry options.'**
  String get attendanceFuelTripsInspectionsAndDocuments;

  /// No description provided for @howDoITurnNotificationsOn.
  ///
  /// In en, this message translates to:
  /// **'How do I turn notifications on or off?'**
  String get howDoITurnNotificationsOn;

  /// No description provided for @useQuickSettingsNotificationsOrAlerts.
  ///
  /// In en, this message translates to:
  /// **'Use Quick Settings → Notifications (or Alerts) on the Settings screen. System permission may still be required on your device.'**
  String get useQuickSettingsNotificationsOrAlerts;

  /// No description provided for @whoDoIContactForAccount.
  ///
  /// In en, this message translates to:
  /// **'Who do I contact for account access?'**
  String get whoDoIContactForAccount;

  /// No description provided for @contactYourFleetAdministratorForCredentials.
  ///
  /// In en, this message translates to:
  /// **'Contact your fleet administrator for credentials, corrections, or access requests. Use Contact Support for product or app issues when email is configured.'**
  String get contactYourFleetAdministratorForCredentials;

  /// No description provided for @initializing.
  ///
  /// In en, this message translates to:
  /// **'Initializing…'**
  String get initializing;

  /// No description provided for @cameraPrototypeRunsOnIosAndroid.
  ///
  /// In en, this message translates to:
  /// **'Camera prototype runs on iOS/Android builds.'**
  String get cameraPrototypeRunsOnIosAndroid;

  /// No description provided for @couldnTLoadAlerts.
  ///
  /// In en, this message translates to:
  /// **'Couldn\'t Load Alerts'**
  String get couldnTLoadAlerts;

  /// No description provided for @weCouldnTFetchLatestAlerts.
  ///
  /// In en, this message translates to:
  /// **'We couldn\'t fetch the latest alerts. Please check your internet connection and try again.'**
  String get weCouldnTFetchLatestAlerts;

  /// No description provided for @syncedJustNow.
  ///
  /// In en, this message translates to:
  /// **'Synced just now'**
  String get syncedJustNow;

  /// No description provided for @completedInProgress.
  ///
  /// In en, this message translates to:
  /// **'{p0} Completed · {p1} In Progress'**
  String completedInProgress(Object p0, Object p1);

  /// No description provided for @noFuelLoggedToday.
  ///
  /// In en, this message translates to:
  /// **'No fuel logged today'**
  String get noFuelLoggedToday;

  /// No description provided for @dueOverdue.
  ///
  /// In en, this message translates to:
  /// **'{p0} Due · {p1} Overdue'**
  String dueOverdue(Object p0, Object p1);

  /// No description provided for @noVehicleAssigned.
  ///
  /// In en, this message translates to:
  /// **'No vehicle assigned'**
  String get noVehicleAssigned;

  /// No description provided for @manageVehicles.
  ///
  /// In en, this message translates to:
  /// **'Manage vehicles'**
  String get manageVehicles;

  /// No description provided for @allTrips.
  ///
  /// In en, this message translates to:
  /// **'All trips'**
  String get allTrips;

  /// No description provided for @allDrivers.
  ///
  /// In en, this message translates to:
  /// **'All drivers'**
  String get allDrivers;

  /// No description provided for @fuelLogs.
  ///
  /// In en, this message translates to:
  /// **'Fuel logs'**
  String get fuelLogs;

  /// No description provided for @maint.
  ///
  /// In en, this message translates to:
  /// **'Maint.'**
  String get maint;

  /// No description provided for @readyToAssign.
  ///
  /// In en, this message translates to:
  /// **'Ready to assign'**
  String get readyToAssign;

  /// No description provided for @viewAll4.
  ///
  /// In en, this message translates to:
  /// **'View all →'**
  String get viewAll4;

  /// No description provided for @passwordExpiresInD.
  ///
  /// In en, this message translates to:
  /// **'Password expires in {p0}d'**
  String passwordExpiresInD(Object p0);

  /// No description provided for @whatIsMyFleetStatus.
  ///
  /// In en, this message translates to:
  /// **'What is my fleet status?'**
  String get whatIsMyFleetStatus;

  /// No description provided for @estimatedSettlementsAllocatedByTripGross.
  ///
  /// In en, this message translates to:
  /// **'Estimated (settlements allocated by trip gross)'**
  String get estimatedSettlementsAllocatedByTripGross;

  /// No description provided for @circleMRadius.
  ///
  /// In en, this message translates to:
  /// **'Circle · {p0} m radius'**
  String circleMRadius(Object p0);

  /// No description provided for @noVehicleStateYetAppearsAfter.
  ///
  /// In en, this message translates to:
  /// **'No vehicle state yet — appears after the next position.'**
  String get noVehicleStateYetAppearsAfter;

  /// No description provided for @notAssignedToAnyVehicleBranch.
  ///
  /// In en, this message translates to:
  /// **'Not assigned to any vehicle, branch, or department.'**
  String get notAssignedToAnyVehicleBranch;

  /// No description provided for @noEnterExitEventsInLast.
  ///
  /// In en, this message translates to:
  /// **'No enter/exit events in the last 7 days.'**
  String get noEnterExitEventsInLast;

  /// No description provided for @tapMapToPlaceCentre.
  ///
  /// In en, this message translates to:
  /// **'Tap the map to place the centre.'**
  String get tapMapToPlaceCentre;

  /// No description provided for @dragPinToMoveSliderSets.
  ///
  /// In en, this message translates to:
  /// **'Drag the pin to move · slider sets radius.'**
  String get dragPinToMoveSliderSets;

  /// No description provided for @tapToAddPoints3Minimum.
  ///
  /// In en, this message translates to:
  /// **'Tap to add points ({p0}/3 minimum).'**
  String tapToAddPoints3Minimum(Object p0);

  /// No description provided for @shapeClosedPointsDragPointsTo.
  ///
  /// In en, this message translates to:
  /// **'Shape closed · {p0} points. Drag points to adjust.'**
  String shapeClosedPointsDragPointsTo(Object p0);

  /// No description provided for @tapOppositeCorner.
  ///
  /// In en, this message translates to:
  /// **'Tap the opposite corner.'**
  String get tapOppositeCorner;

  /// No description provided for @tapOneCornerThenOppositeCorner.
  ///
  /// In en, this message translates to:
  /// **'Tap one corner, then the opposite corner.'**
  String get tapOneCornerThenOppositeCorner;

  /// No description provided for @dragCornerToResize.
  ///
  /// In en, this message translates to:
  /// **'Drag a corner to resize.'**
  String get dragCornerToResize;

  /// No description provided for @showAllVehiclesOfflineMoreThan.
  ///
  /// In en, this message translates to:
  /// **'Show all vehicles offline more than 15 minutes'**
  String get showAllVehiclesOfflineMoreThan;

  /// No description provided for @showOverspeedVehiclesRightNow.
  ///
  /// In en, this message translates to:
  /// **'Show overspeed vehicles right now'**
  String get showOverspeedVehiclesRightNow;

  /// No description provided for @summarizeTodaySGpsAlerts.
  ///
  /// In en, this message translates to:
  /// **'Summarize today\'s GPS alerts'**
  String get summarizeTodaySGpsAlerts;

  /// No description provided for @whichVehiclesHaveLowBattery.
  ///
  /// In en, this message translates to:
  /// **'Which vehicles have low battery?'**
  String get whichVehiclesHaveLowBattery;

  /// No description provided for @listGeofenceViolationsToday.
  ///
  /// In en, this message translates to:
  /// **'List geofence violations today'**
  String get listGeofenceViolationsToday;

  /// No description provided for @circleM.
  ///
  /// In en, this message translates to:
  /// **'Circle · {p0} m'**
  String circleM(Object p0);

  /// No description provided for @imeiUniqueId.
  ///
  /// In en, this message translates to:
  /// **'IMEI / Unique ID'**
  String get imeiUniqueId;

  /// No description provided for @expiryDateOptional.
  ///
  /// In en, this message translates to:
  /// **'Expiry date (optional)'**
  String get expiryDateOptional;

  /// No description provided for @tryClearingSearchOrFilters.
  ///
  /// In en, this message translates to:
  /// **'Try clearing search or filters.'**
  String get tryClearingSearchOrFilters;

  /// No description provided for @n0VehiclesVehiclesForThisTenant.
  ///
  /// In en, this message translates to:
  /// **'0 vehicles — vehicles for this tenant will appear here once added.'**
  String get n0VehiclesVehiclesForThisTenant;

  /// No description provided for @sessionExpiredPleaseSignInAgain2.
  ///
  /// In en, this message translates to:
  /// **'Session expired — please sign in again.'**
  String get sessionExpiredPleaseSignInAgain2;

  /// No description provided for @accessRestrictedYourAccountRoleOr.
  ///
  /// In en, this message translates to:
  /// **'Access restricted — your account role or tenant plan does not include this permission. Try signing out and back in if permissions were recently updated.'**
  String get accessRestrictedYourAccountRoleOr;

  /// No description provided for @couldNotLoadVehicles.
  ///
  /// In en, this message translates to:
  /// **'Could not load vehicles'**
  String get couldNotLoadVehicles;

  /// No description provided for @noLiveVehicles.
  ///
  /// In en, this message translates to:
  /// **'No live vehicles'**
  String get noLiveVehicles;

  /// No description provided for @noVehiclesCurrentlyReporting.
  ///
  /// In en, this message translates to:
  /// **'No vehicles currently reporting'**
  String get noVehiclesCurrentlyReporting;

  /// No description provided for @fleetDataNotLoadedYet.
  ///
  /// In en, this message translates to:
  /// **'Fleet data not loaded yet'**
  String get fleetDataNotLoadedYet;

  /// No description provided for @fleetDataUpdated.
  ///
  /// In en, this message translates to:
  /// **'Fleet data updated {p0}'**
  String fleetDataUpdated(Object p0);

  /// No description provided for @vehicleCannotBeAssigned.
  ///
  /// In en, this message translates to:
  /// **'Vehicle cannot be assigned.'**
  String get vehicleCannotBeAssigned;

  /// No description provided for @avgMax.
  ///
  /// In en, this message translates to:
  /// **'Avg / Max'**
  String get avgMax;

  /// No description provided for @distanceSoFar.
  ///
  /// In en, this message translates to:
  /// **'Distance so far'**
  String get distanceSoFar;

  /// No description provided for @unknown.
  ///
  /// In en, this message translates to:
  /// **'Unknown'**
  String get unknown;

  /// No description provided for @positionAvailable.
  ///
  /// In en, this message translates to:
  /// **'Position available'**
  String get positionAvailable;

  /// No description provided for @sosCouldNotReachServerCall.
  ///
  /// In en, this message translates to:
  /// **'SOS could not reach the server: {p0} Call for help directly below.'**
  String sosCouldNotReachServerCall(Object p0);

  /// No description provided for @thisTripHasNoPickupOr.
  ///
  /// In en, this message translates to:
  /// **'This trip has no pickup or drop-off coordinates.'**
  String get thisTripHasNoPickupOr;

  /// No description provided for @somethingWentWrong.
  ///
  /// In en, this message translates to:
  /// **'Something went wrong'**
  String get somethingWentWrong;

  /// No description provided for @search.
  ///
  /// In en, this message translates to:
  /// **'Search…'**
  String get search;

  /// No description provided for @noActiveFleetAlertsAtMoment.
  ///
  /// In en, this message translates to:
  /// **'No active fleet alerts at the moment.'**
  String get noActiveFleetAlertsAtMoment;

  /// No description provided for @resolvedFleetAlertsWillAppearHere.
  ///
  /// In en, this message translates to:
  /// **'Resolved fleet alerts will appear here.'**
  String get resolvedFleetAlertsWillAppearHere;

  /// No description provided for @thereAreNoActiveAlertsFor.
  ///
  /// In en, this message translates to:
  /// **'There are no active {p0} alerts for your fleet right now.'**
  String thereAreNoActiveAlertsFor(Object p0);

  /// No description provided for @thereAreNoAlertsMatchingYour.
  ///
  /// In en, this message translates to:
  /// **'There are no alerts matching your selected filters.'**
  String get thereAreNoAlertsMatchingYour;

  /// No description provided for @resolutionNotes2.
  ///
  /// In en, this message translates to:
  /// **'Resolution notes…'**
  String get resolutionNotes2;

  /// No description provided for @tripInfo.
  ///
  /// In en, this message translates to:
  /// **'Trip info'**
  String get tripInfo;

  /// No description provided for @route2.
  ///
  /// In en, this message translates to:
  /// **'Route #{p0}'**
  String route2(Object p0);

  /// No description provided for @passengers.
  ///
  /// In en, this message translates to:
  /// **'Passengers'**
  String get passengers;

  /// No description provided for @amount.
  ///
  /// In en, this message translates to:
  /// **'Amount'**
  String get amount;

  /// No description provided for @dispatch.
  ///
  /// In en, this message translates to:
  /// **'Dispatch'**
  String get dispatch;

  /// No description provided for @unassigned.
  ///
  /// In en, this message translates to:
  /// **'Unassigned'**
  String get unassigned;

  /// No description provided for @queue.
  ///
  /// In en, this message translates to:
  /// **'Queue'**
  String get queue;

  /// No description provided for @confirmed.
  ///
  /// In en, this message translates to:
  /// **'Confirmed'**
  String get confirmed;

  /// No description provided for @selectVehicleForThisDriver.
  ///
  /// In en, this message translates to:
  /// **'Select a vehicle for this driver'**
  String get selectVehicleForThisDriver;

  /// No description provided for @selectVehicleForThisBooking.
  ///
  /// In en, this message translates to:
  /// **'Select a vehicle for this booking'**
  String get selectVehicleForThisBooking;

  /// No description provided for @selectVehicleForThisTrip.
  ///
  /// In en, this message translates to:
  /// **'Select a vehicle for this trip'**
  String get selectVehicleForThisTrip;

  /// No description provided for @selectDriver.
  ///
  /// In en, this message translates to:
  /// **'Select a driver'**
  String get selectDriver;

  /// No description provided for @selectDriverForThisBooking.
  ///
  /// In en, this message translates to:
  /// **'Select a driver for this booking'**
  String get selectDriverForThisBooking;

  /// No description provided for @selectDriverForThisTrip.
  ///
  /// In en, this message translates to:
  /// **'Select a driver for this trip'**
  String get selectDriverForThisTrip;

  /// No description provided for @selectDriverForThisVehicle.
  ///
  /// In en, this message translates to:
  /// **'Select a driver for this vehicle'**
  String get selectDriverForThisVehicle;

  /// No description provided for @serverUnavailableCheckYourConnection.
  ///
  /// In en, this message translates to:
  /// **'Server unavailable — check your connection. ({p0})'**
  String serverUnavailableCheckYourConnection(Object p0);

  /// No description provided for @couldNotLoadPullToRefresh.
  ///
  /// In en, this message translates to:
  /// **'Could not load {p0}: {p1}. Pull to refresh.'**
  String couldNotLoadPullToRefresh(Object p0, Object p1);

  /// No description provided for @someSectionsCouldNotLoadPull.
  ///
  /// In en, this message translates to:
  /// **'Some sections could not load: {p0}. Pull to refresh.'**
  String someSectionsCouldNotLoadPull(Object p0);

  /// No description provided for @todayAtGlance.
  ///
  /// In en, this message translates to:
  /// **'Today at a glance'**
  String get todayAtGlance;

  /// No description provided for @liveFleet.
  ///
  /// In en, this message translates to:
  /// **'Live fleet'**
  String get liveFleet;

  /// No description provided for @vehiclesNeedingAttention.
  ///
  /// In en, this message translates to:
  /// **'Vehicles Needing Attention'**
  String get vehiclesNeedingAttention;

  /// No description provided for @neverSeen.
  ///
  /// In en, this message translates to:
  /// **'Never Seen'**
  String get neverSeen;

  /// No description provided for @fleetHealth.
  ///
  /// In en, this message translates to:
  /// **'Fleet Health'**
  String get fleetHealth;

  /// No description provided for @todaySKpis.
  ///
  /// In en, this message translates to:
  /// **'Today\'s KPIs'**
  String get todaySKpis;

  /// No description provided for @myVehicle.
  ///
  /// In en, this message translates to:
  /// **'My vehicle'**
  String get myVehicle;

  /// No description provided for @pendingAssignments.
  ///
  /// In en, this message translates to:
  /// **'Pending assignments'**
  String get pendingAssignments;

  /// No description provided for @documentsLicenses.
  ///
  /// In en, this message translates to:
  /// **'Documents & licenses'**
  String get documentsLicenses;

  /// No description provided for @trackInRealTime.
  ///
  /// In en, this message translates to:
  /// **'Track in real-time'**
  String get trackInRealTime;

  /// No description provided for @viewAllAlerts.
  ///
  /// In en, this message translates to:
  /// **'View all alerts'**
  String get viewAllAlerts;

  /// No description provided for @analyticsInsights.
  ///
  /// In en, this message translates to:
  /// **'Analytics & insights'**
  String get analyticsInsights;

  /// No description provided for @quickActions.
  ///
  /// In en, this message translates to:
  /// **'Quick Actions'**
  String get quickActions;

  /// No description provided for @licenseCompliance.
  ///
  /// In en, this message translates to:
  /// **'License & compliance'**
  String get licenseCompliance;

  /// No description provided for @license.
  ///
  /// In en, this message translates to:
  /// **'License'**
  String get license;

  /// No description provided for @expiry.
  ///
  /// In en, this message translates to:
  /// **'Expiry'**
  String get expiry;

  /// No description provided for @licenseStatus.
  ///
  /// In en, this message translates to:
  /// **'License status'**
  String get licenseStatus;

  /// No description provided for @expiringSoon.
  ///
  /// In en, this message translates to:
  /// **'Expiring soon'**
  String get expiringSoon;

  /// No description provided for @valid.
  ///
  /// In en, this message translates to:
  /// **'Valid'**
  String get valid;

  /// No description provided for @verification.
  ///
  /// In en, this message translates to:
  /// **'Verification'**
  String get verification;

  /// No description provided for @assignment.
  ///
  /// In en, this message translates to:
  /// **'Assignment'**
  String get assignment;

  /// No description provided for @plate.
  ///
  /// In en, this message translates to:
  /// **'Plate'**
  String get plate;

  /// No description provided for @branch2.
  ///
  /// In en, this message translates to:
  /// **'Branch'**
  String get branch2;

  /// No description provided for @availability.
  ///
  /// In en, this message translates to:
  /// **'Availability'**
  String get availability;

  /// No description provided for @rating.
  ///
  /// In en, this message translates to:
  /// **'Rating'**
  String get rating;

  /// No description provided for @assignmentHistory.
  ///
  /// In en, this message translates to:
  /// **'Assignment history'**
  String get assignmentHistory;

  /// No description provided for @performance.
  ///
  /// In en, this message translates to:
  /// **'Performance'**
  String get performance;

  /// No description provided for @violations.
  ///
  /// In en, this message translates to:
  /// **'Violations'**
  String get violations;

  /// No description provided for @attendance30Days.
  ///
  /// In en, this message translates to:
  /// **'Attendance (30 days)'**
  String get attendance30Days;

  /// No description provided for @hireDate.
  ///
  /// In en, this message translates to:
  /// **'Hire date'**
  String get hireDate;

  /// No description provided for @experience.
  ///
  /// In en, this message translates to:
  /// **'Experience'**
  String get experience;

  /// No description provided for @completion.
  ///
  /// In en, this message translates to:
  /// **'Completion'**
  String get completion;

  /// No description provided for @revenue.
  ///
  /// In en, this message translates to:
  /// **'Revenue'**
  String get revenue;

  /// No description provided for @presentDays.
  ///
  /// In en, this message translates to:
  /// **'Present days'**
  String get presentDays;

  /// No description provided for @assigned.
  ///
  /// In en, this message translates to:
  /// **'Assigned'**
  String get assigned;

  /// No description provided for @realtimeLastUpdate.
  ///
  /// In en, this message translates to:
  /// **'Realtime: {p0} · Last update {p1}'**
  String realtimeLastUpdate(Object p0, Object p1);

  /// No description provided for @youDoNotHavePermissionTo3.
  ///
  /// In en, this message translates to:
  /// **'You do not have permission to view GPS trip history.'**
  String get youDoNotHavePermissionTo3;

  /// No description provided for @thisPeriodIsTakingLongerThan.
  ///
  /// In en, this message translates to:
  /// **'This period is taking longer than usual to load. Tap Retry, or choose a shorter range.'**
  String get thisPeriodIsTakingLongerThan;

  /// No description provided for @speed.
  ///
  /// In en, this message translates to:
  /// **'Speed'**
  String get speed;

  /// No description provided for @lastGpsUpdate.
  ///
  /// In en, this message translates to:
  /// **'Last GPS update'**
  String get lastGpsUpdate;

  /// No description provided for @noGpsData.
  ///
  /// In en, this message translates to:
  /// **'No GPS data'**
  String get noGpsData;

  /// No description provided for @vehiclesInThisZone.
  ///
  /// In en, this message translates to:
  /// **'Vehicles in this zone'**
  String get vehiclesInThisZone;

  /// No description provided for @recentEvents7Days.
  ///
  /// In en, this message translates to:
  /// **'Recent events (7 days)'**
  String get recentEvents7Days;

  /// No description provided for @notInsideAnyZone.
  ///
  /// In en, this message translates to:
  /// **'Not inside any zone · {p0}'**
  String notInsideAnyZone(Object p0);

  /// No description provided for @notInsideAnyZoneNearestCircle.
  ///
  /// In en, this message translates to:
  /// **'Not inside any zone · nearest circle {p0} ({p1} m) · {p2}'**
  String notInsideAnyZoneNearestCircle(Object p0, Object p1, Object p2);

  /// No description provided for @whyIsThisRequestRejected.
  ///
  /// In en, this message translates to:
  /// **'Why is this request rejected?'**
  String get whyIsThisRequestRejected;

  /// No description provided for @requestRejected.
  ///
  /// In en, this message translates to:
  /// **'Request rejected'**
  String get requestRejected;

  /// No description provided for @convertedToWorkOrder.
  ///
  /// In en, this message translates to:
  /// **'Converted to work order'**
  String get convertedToWorkOrder;

  /// No description provided for @type.
  ///
  /// In en, this message translates to:
  /// **'Type'**
  String get type;

  /// No description provided for @date.
  ///
  /// In en, this message translates to:
  /// **'Date'**
  String get date;

  /// No description provided for @location.
  ///
  /// In en, this message translates to:
  /// **'Location'**
  String get location;

  /// No description provided for @driverNotes.
  ///
  /// In en, this message translates to:
  /// **'Driver notes'**
  String get driverNotes;

  /// No description provided for @approved.
  ///
  /// In en, this message translates to:
  /// **'Approved'**
  String get approved;

  /// No description provided for @rejection.
  ///
  /// In en, this message translates to:
  /// **'Rejection'**
  String get rejection;

  /// No description provided for @rejectedBy.
  ///
  /// In en, this message translates to:
  /// **'Rejected by'**
  String get rejectedBy;

  /// No description provided for @requestApproved.
  ///
  /// In en, this message translates to:
  /// **'Request approved'**
  String get requestApproved;

  /// No description provided for @workshop.
  ///
  /// In en, this message translates to:
  /// **'Workshop'**
  String get workshop;

  /// No description provided for @technician.
  ///
  /// In en, this message translates to:
  /// **'Technician'**
  String get technician;

  /// No description provided for @labor.
  ///
  /// In en, this message translates to:
  /// **'Labor'**
  String get labor;

  /// No description provided for @parts.
  ///
  /// In en, this message translates to:
  /// **'Parts'**
  String get parts;

  /// No description provided for @totalCost2.
  ///
  /// In en, this message translates to:
  /// **'Total cost'**
  String get totalCost2;

  /// No description provided for @created.
  ///
  /// In en, this message translates to:
  /// **'Created'**
  String get created;

  /// No description provided for @start.
  ///
  /// In en, this message translates to:
  /// **'Start'**
  String get start;

  /// No description provided for @techNotes.
  ///
  /// In en, this message translates to:
  /// **'Tech notes'**
  String get techNotes;

  /// No description provided for @describeIssueMin10Chars.
  ///
  /// In en, this message translates to:
  /// **'Describe the issue (min 10 chars)'**
  String get describeIssueMin10Chars;

  /// No description provided for @eGOilChange.
  ///
  /// In en, this message translates to:
  /// **'e.g. Oil Change'**
  String get eGOilChange;

  /// No description provided for @due.
  ///
  /// In en, this message translates to:
  /// **'Due'**
  String get due;

  /// No description provided for @lastService.
  ///
  /// In en, this message translates to:
  /// **'Last service'**
  String get lastService;

  /// No description provided for @noUpcomingMaintenance.
  ///
  /// In en, this message translates to:
  /// **'No upcoming maintenance for your vehicle.'**
  String get noUpcomingMaintenance;

  /// No description provided for @inShop.
  ///
  /// In en, this message translates to:
  /// **'In shop'**
  String get inShop;

  /// No description provided for @overdue.
  ///
  /// In en, this message translates to:
  /// **'Overdue'**
  String get overdue;

  /// No description provided for @activeWo.
  ///
  /// In en, this message translates to:
  /// **'Active WO'**
  String get activeWo;

  /// No description provided for @destination.
  ///
  /// In en, this message translates to:
  /// **'Destination'**
  String get destination;

  /// No description provided for @openAlerts.
  ///
  /// In en, this message translates to:
  /// **'Open alerts'**
  String get openAlerts;

  /// No description provided for @scheduled.
  ///
  /// In en, this message translates to:
  /// **'Scheduled'**
  String get scheduled;

  /// No description provided for @live.
  ///
  /// In en, this message translates to:
  /// **'Live'**
  String get live;

  /// No description provided for @ofLabel.
  ///
  /// In en, this message translates to:
  /// **'#{p0} of {p1}'**
  String ofLabel(Object p0, Object p1);

  /// No description provided for @topPerformerYouQualifyForFleet.
  ///
  /// In en, this message translates to:
  /// **'Top performer — you qualify for fleet rewards this period.'**
  String get topPerformerYouQualifyForFleet;

  /// No description provided for @coachingRecommendedReviewSafetyAndOn.
  ///
  /// In en, this message translates to:
  /// **'Coaching recommended — review safety and on-time targets with dispatch.'**
  String get coachingRecommendedReviewSafetyAndOn;

  /// No description provided for @someTelematicsInputsWereUnavailableScore.
  ///
  /// In en, this message translates to:
  /// **'Some telematics inputs were unavailable; score uses trips and alerts only.'**
  String get someTelematicsInputsWereUnavailableScore;

  /// No description provided for @fullName.
  ///
  /// In en, this message translates to:
  /// **'Full name'**
  String get fullName;

  /// No description provided for @email2.
  ///
  /// In en, this message translates to:
  /// **'Email'**
  String get email2;

  /// No description provided for @organization2.
  ///
  /// In en, this message translates to:
  /// **'Organization'**
  String get organization2;

  /// No description provided for @organizationRole2.
  ///
  /// In en, this message translates to:
  /// **'Organization role'**
  String get organizationRole2;

  /// No description provided for @department.
  ///
  /// In en, this message translates to:
  /// **'Department'**
  String get department;

  /// No description provided for @jobTitle.
  ///
  /// In en, this message translates to:
  /// **'Job title'**
  String get jobTitle;

  /// No description provided for @driverId.
  ///
  /// In en, this message translates to:
  /// **'Driver ID'**
  String get driverId;

  /// No description provided for @youDoNotHavePermissionTo4.
  ///
  /// In en, this message translates to:
  /// **'You do not have permission to view reports.'**
  String get youDoNotHavePermissionTo4;

  /// No description provided for @sessionExpiredPleaseSignInAgain.
  ///
  /// In en, this message translates to:
  /// **'Session expired. Please sign in again.'**
  String get sessionExpiredPleaseSignInAgain;

  /// No description provided for @couldNotReachServerCheckYour.
  ///
  /// In en, this message translates to:
  /// **'Could not reach the server. Check your connection and try again.'**
  String get couldNotReachServerCheckYour;

  /// No description provided for @couldNotLoadThisReportTry.
  ///
  /// In en, this message translates to:
  /// **'Could not load this report. Try again.'**
  String get couldNotLoadThisReportTry;

  /// No description provided for @reportType.
  ///
  /// In en, this message translates to:
  /// **'Report type'**
  String get reportType;

  /// No description provided for @dateRange.
  ///
  /// In en, this message translates to:
  /// **'Date range'**
  String get dateRange;

  /// No description provided for @emulatorSimulator.
  ///
  /// In en, this message translates to:
  /// **'Emulator / simulator'**
  String get emulatorSimulator;

  /// No description provided for @rootedAndroid.
  ///
  /// In en, this message translates to:
  /// **'Rooted (Android)'**
  String get rootedAndroid;

  /// No description provided for @jailbrokenIos.
  ///
  /// In en, this message translates to:
  /// **'Jailbroken (iOS)'**
  String get jailbrokenIos;

  /// No description provided for @tamperSignals.
  ///
  /// In en, this message translates to:
  /// **'Tamper signals'**
  String get tamperSignals;

  /// No description provided for @tlsPinningConfigured.
  ///
  /// In en, this message translates to:
  /// **'TLS pinning configured'**
  String get tlsPinningConfigured;

  /// No description provided for @platform.
  ///
  /// In en, this message translates to:
  /// **'Platform'**
  String get platform;

  /// No description provided for @model.
  ///
  /// In en, this message translates to:
  /// **'Model'**
  String get model;

  /// No description provided for @package.
  ///
  /// In en, this message translates to:
  /// **'Package'**
  String get package;

  /// No description provided for @installer.
  ///
  /// In en, this message translates to:
  /// **'Installer'**
  String get installer;

  /// No description provided for @deviceId.
  ///
  /// In en, this message translates to:
  /// **'Device id'**
  String get deviceId;

  /// No description provided for @environment2.
  ///
  /// In en, this message translates to:
  /// **'Environment'**
  String get environment2;

  /// No description provided for @supportEmailIsNotConfiguredFor.
  ///
  /// In en, this message translates to:
  /// **'Support email is not configured for this build.'**
  String get supportEmailIsNotConfiguredFor;

  /// No description provided for @locationIsUsedWhileOnDuty.
  ///
  /// In en, this message translates to:
  /// **'Location is used while on duty or on active trips for live tracking, navigation, ETA, and safety. Background GPS can be managed from Settings when your role allows. Denying location permission limits navigation and live tracking.'**
  String get locationIsUsedWhileOnDuty;

  /// No description provided for @actionsQueuedOfflineAttendanceFuelTrips.
  ///
  /// In en, this message translates to:
  /// **'Actions queued offline (attendance, fuel, trips, inspections, documents) sync when connectivity returns. Open Sync & Connectivity from Settings when available to review pending or failed items.'**
  String get actionsQueuedOfflineAttendanceFuelTrips;

  /// No description provided for @tripAcceptedNavigateToPickup.
  ///
  /// In en, this message translates to:
  /// **'Trip accepted. Navigate to pickup.'**
  String get tripAcceptedNavigateToPickup;

  /// No description provided for @arrivedAtPickupNotifyPassengerTo.
  ///
  /// In en, this message translates to:
  /// **'Arrived at pickup. Notify passenger to board.'**
  String get arrivedAtPickupNotifyPassengerTo;

  /// No description provided for @passengerOnboardNavigateToDropOff.
  ///
  /// In en, this message translates to:
  /// **'Passenger onboard. Navigate to drop-off.'**
  String get passengerOnboardNavigateToDropOff;

  /// No description provided for @tripCompletedSuccessfully.
  ///
  /// In en, this message translates to:
  /// **'Trip completed successfully.'**
  String get tripCompletedSuccessfully;

  /// No description provided for @tripDeclined.
  ///
  /// In en, this message translates to:
  /// **'Trip declined.'**
  String get tripDeclined;

  /// No description provided for @whyAreYouRejectingThisTrip.
  ///
  /// In en, this message translates to:
  /// **'Why are you rejecting this trip?'**
  String get whyAreYouRejectingThisTrip;

  /// No description provided for @fare.
  ///
  /// In en, this message translates to:
  /// **'Fare'**
  String get fare;

  /// No description provided for @source.
  ///
  /// In en, this message translates to:
  /// **'Source'**
  String get source;

  /// No description provided for @entered.
  ///
  /// In en, this message translates to:
  /// **'Entered'**
  String get entered;

  /// No description provided for @exited.
  ///
  /// In en, this message translates to:
  /// **'Exited'**
  String get exited;

  /// No description provided for @sosAlert.
  ///
  /// In en, this message translates to:
  /// **'SOS alert'**
  String get sosAlert;

  /// No description provided for @onlinePoweredBySheikhgoAi.
  ///
  /// In en, this message translates to:
  /// **'Online · Powered by SheikhGo AI'**
  String get onlinePoweredBySheikhgoAi;

  /// No description provided for @toolsModeSheikhgoAi.
  ///
  /// In en, this message translates to:
  /// **'Tools mode · SheikhGo AI'**
  String get toolsModeSheikhgoAi;

  /// No description provided for @retrying.
  ///
  /// In en, this message translates to:
  /// **'Retrying…'**
  String get retrying;

  /// No description provided for @active2.
  ///
  /// In en, this message translates to:
  /// **'Active ({p0})'**
  String active2(Object p0);

  /// No description provided for @resolved.
  ///
  /// In en, this message translates to:
  /// **'Resolved'**
  String get resolved;

  /// No description provided for @resolved2.
  ///
  /// In en, this message translates to:
  /// **'Resolved ({p0})'**
  String resolved2(Object p0);

  /// No description provided for @vehicle.
  ///
  /// In en, this message translates to:
  /// **'Vehicle #{p0}'**
  String vehicle(Object p0);

  /// No description provided for @operatorLabel.
  ///
  /// In en, this message translates to:
  /// **'operator'**
  String get operatorLabel;

  /// No description provided for @phoneIsRequired.
  ///
  /// In en, this message translates to:
  /// **'Phone is required'**
  String get phoneIsRequired;

  /// No description provided for @codeIsRequired.
  ///
  /// In en, this message translates to:
  /// **'Code is required'**
  String get codeIsRequired;

  /// No description provided for @atLeast6Characters.
  ///
  /// In en, this message translates to:
  /// **'At least 6 characters'**
  String get atLeast6Characters;

  /// No description provided for @passwordsDoNotMatch.
  ///
  /// In en, this message translates to:
  /// **'Passwords do not match'**
  String get passwordsDoNotMatch;

  /// No description provided for @customer.
  ///
  /// In en, this message translates to:
  /// **'Customer #{p0}'**
  String customer(Object p0);

  /// No description provided for @noDriver.
  ///
  /// In en, this message translates to:
  /// **'No driver'**
  String get noDriver;

  /// No description provided for @noVehicle.
  ///
  /// In en, this message translates to:
  /// **'No vehicle'**
  String get noVehicle;

  /// No description provided for @noMatchesForTryAnotherSearch.
  ///
  /// In en, this message translates to:
  /// **'No matches for “{p0}”. Try another search.'**
  String noMatchesForTryAnotherSearch(Object p0);

  /// No description provided for @typeAtLeast2Characters.
  ///
  /// In en, this message translates to:
  /// **'Type at least 2 characters'**
  String get typeAtLeast2Characters;

  /// No description provided for @noMatches.
  ///
  /// In en, this message translates to:
  /// **'No matches'**
  String get noMatches;

  /// No description provided for @hereSWhatSOnYour.
  ///
  /// In en, this message translates to:
  /// **'Here\'s what\'s on your schedule'**
  String get hereSWhatSOnYour;

  /// No description provided for @fleetCommandOverview.
  ///
  /// In en, this message translates to:
  /// **'Fleet command overview.'**
  String get fleetCommandOverview;

  /// No description provided for @viewAll2.
  ///
  /// In en, this message translates to:
  /// **'View All ({p0})'**
  String viewAll2(Object p0);

  /// No description provided for @viewAll3.
  ///
  /// In en, this message translates to:
  /// **'View All'**
  String get viewAll3;

  /// No description provided for @kmL.
  ///
  /// In en, this message translates to:
  /// **'{p0} km/L'**
  String kmL(Object p0);

  /// No description provided for @expired3.
  ///
  /// In en, this message translates to:
  /// **'Expired {p0}'**
  String expired3(Object p0);

  /// No description provided for @expiresInDays.
  ///
  /// In en, this message translates to:
  /// **'Expires in {p0} days ({p1})'**
  String expiresInDays(Object p0, Object p1);

  /// No description provided for @expires.
  ///
  /// In en, this message translates to:
  /// **'Expires {p0}'**
  String expires(Object p0);

  /// No description provided for @replace.
  ///
  /// In en, this message translates to:
  /// **'Replace'**
  String get replace;

  /// No description provided for @upload.
  ///
  /// In en, this message translates to:
  /// **'Upload'**
  String get upload;

  /// No description provided for @currentVehicle.
  ///
  /// In en, this message translates to:
  /// **'current vehicle'**
  String get currentVehicle;

  /// No description provided for @vehicleTransferred.
  ///
  /// In en, this message translates to:
  /// **'Vehicle transferred'**
  String get vehicleTransferred;

  /// No description provided for @reassign.
  ///
  /// In en, this message translates to:
  /// **'Reassign'**
  String get reassign;

  /// No description provided for @editDriver.
  ///
  /// In en, this message translates to:
  /// **'Edit driver'**
  String get editDriver;

  /// No description provided for @requiredLabel.
  ///
  /// In en, this message translates to:
  /// **'Required'**
  String get requiredLabel;

  /// No description provided for @enterValidEmail.
  ///
  /// In en, this message translates to:
  /// **'Enter a valid email'**
  String get enterValidEmail;

  /// No description provided for @selectDate.
  ///
  /// In en, this message translates to:
  /// **'Select date'**
  String get selectDate;

  /// No description provided for @saveChanges.
  ///
  /// In en, this message translates to:
  /// **'Save changes'**
  String get saveChanges;

  /// No description provided for @createDriver.
  ///
  /// In en, this message translates to:
  /// **'Create driver'**
  String get createDriver;

  /// No description provided for @addYourFirstDriverToBuild.
  ///
  /// In en, this message translates to:
  /// **'Add your first driver to build the roster.'**
  String get addYourFirstDriverToBuild;

  /// No description provided for @driversWillAppearHereOnceAdded.
  ///
  /// In en, this message translates to:
  /// **'Drivers will appear here once added to the fleet.'**
  String get driversWillAppearHereOnceAdded;

  /// No description provided for @updating.
  ///
  /// In en, this message translates to:
  /// **'Updating…'**
  String get updating;

  /// No description provided for @tapDriverForProfileDocs.
  ///
  /// In en, this message translates to:
  /// **'Tap a driver for profile & docs'**
  String get tapDriverForProfileDocs;

  /// No description provided for @driverSettlements.
  ///
  /// In en, this message translates to:
  /// **'Driver settlements'**
  String get driverSettlements;

  /// No description provided for @noSettlementsYet.
  ///
  /// In en, this message translates to:
  /// **'No settlements yet'**
  String get noSettlementsYet;

  /// No description provided for @expiresD.
  ///
  /// In en, this message translates to:
  /// **'Expires {p0} ({p1}d)'**
  String expiresD(Object p0, Object p1);

  /// No description provided for @tripInsight.
  ///
  /// In en, this message translates to:
  /// **'Trip insight'**
  String get tripInsight;

  /// No description provided for @thisDriver.
  ///
  /// In en, this message translates to:
  /// **'This driver'**
  String get thisDriver;

  /// No description provided for @driver3.
  ///
  /// In en, this message translates to:
  /// **'Driver: {p0}'**
  String driver3(Object p0);

  /// No description provided for @driverUnassigned2.
  ///
  /// In en, this message translates to:
  /// **'Driver: Unassigned'**
  String get driverUnassigned2;

  /// No description provided for @fleet.
  ///
  /// In en, this message translates to:
  /// **'Fleet'**
  String get fleet;

  /// No description provided for @filter3.
  ///
  /// In en, this message translates to:
  /// **'Filter ({p0})'**
  String filter3(Object p0);

  /// No description provided for @inactive2.
  ///
  /// In en, this message translates to:
  /// **' · inactive'**
  String get inactive2;

  /// No description provided for @disconnected.
  ///
  /// In en, this message translates to:
  /// **'disconnected'**
  String get disconnected;

  /// No description provided for @noSyncYet.
  ///
  /// In en, this message translates to:
  /// **'no sync yet'**
  String get noSyncYet;

  /// No description provided for @sAgo.
  ///
  /// In en, this message translates to:
  /// **'{p0}s ago'**
  String sAgo(Object p0);

  /// No description provided for @stopFollow.
  ///
  /// In en, this message translates to:
  /// **'Stop follow'**
  String get stopFollow;

  /// No description provided for @followVehicle.
  ///
  /// In en, this message translates to:
  /// **'Follow vehicle'**
  String get followVehicle;

  /// No description provided for @pause.
  ///
  /// In en, this message translates to:
  /// **'Pause'**
  String get pause;

  /// No description provided for @replayFromStart.
  ///
  /// In en, this message translates to:
  /// **'Replay from start'**
  String get replayFromStart;

  /// No description provided for @play.
  ///
  /// In en, this message translates to:
  /// **'Play'**
  String get play;

  /// No description provided for @parking2.
  ///
  /// In en, this message translates to:
  /// **'Parking ({p0})'**
  String parking2(Object p0);

  /// No description provided for @stop2.
  ///
  /// In en, this message translates to:
  /// **'Stop ({p0})'**
  String stop2(Object p0);

  /// No description provided for @hideStopMarkers.
  ///
  /// In en, this message translates to:
  /// **'Hide stop markers'**
  String get hideStopMarkers;

  /// No description provided for @showStopMarkers.
  ///
  /// In en, this message translates to:
  /// **'Show stop markers'**
  String get showStopMarkers;

  /// No description provided for @playing.
  ///
  /// In en, this message translates to:
  /// **'Playing'**
  String get playing;

  /// No description provided for @finished.
  ///
  /// In en, this message translates to:
  /// **'Finished'**
  String get finished;

  /// No description provided for @paused.
  ///
  /// In en, this message translates to:
  /// **'Paused'**
  String get paused;

  /// No description provided for @freePan.
  ///
  /// In en, this message translates to:
  /// **'Free pan'**
  String get freePan;

  /// No description provided for @noTripsFound.
  ///
  /// In en, this message translates to:
  /// **'No trips found'**
  String get noTripsFound;

  /// No description provided for @noMotionTripsInThisRange.
  ///
  /// In en, this message translates to:
  /// **'No motion trips in this range'**
  String get noMotionTripsInThisRange;

  /// No description provided for @noTripsInThisRange.
  ///
  /// In en, this message translates to:
  /// **'No trips in this range'**
  String get noTripsInThisRange;

  /// No description provided for @thereAreNoTripsForSelected.
  ///
  /// In en, this message translates to:
  /// **'There are no trips for the selected period.'**
  String get thereAreNoTripsForSelected;

  /// No description provided for @tryAllOrChooseWiderDate.
  ///
  /// In en, this message translates to:
  /// **'Try All, or choose a wider date range.'**
  String get tryAllOrChooseWiderDate;

  /// No description provided for @notAssigned.
  ///
  /// In en, this message translates to:
  /// **'Not assigned'**
  String get notAssigned;

  /// No description provided for @trackerDetailsUnavailablePullToRetry.
  ///
  /// In en, this message translates to:
  /// **'Tracker details unavailable. Pull to retry.'**
  String get trackerDetailsUnavailablePullToRetry;

  /// No description provided for @trackerMayBeOfflineOrAwaiting.
  ///
  /// In en, this message translates to:
  /// **'Tracker may be offline or awaiting first fix.'**
  String get trackerMayBeOfflineOrAwaiting;

  /// No description provided for @followOn.
  ///
  /// In en, this message translates to:
  /// **'Follow on'**
  String get followOn;

  /// No description provided for @followOff.
  ///
  /// In en, this message translates to:
  /// **'Follow off'**
  String get followOff;

  /// No description provided for @tracker.
  ///
  /// In en, this message translates to:
  /// **'Tracker'**
  String get tracker;

  /// No description provided for @online2.
  ///
  /// In en, this message translates to:
  /// **'ONLINE'**
  String get online2;

  /// No description provided for @offline2.
  ///
  /// In en, this message translates to:
  /// **'OFFLINE'**
  String get offline2;

  /// No description provided for @following.
  ///
  /// In en, this message translates to:
  /// **'Following'**
  String get following;

  /// No description provided for @follow.
  ///
  /// In en, this message translates to:
  /// **'Follow'**
  String get follow;

  /// No description provided for @pickCustomDateTime.
  ///
  /// In en, this message translates to:
  /// **'Pick custom date & time'**
  String get pickCustomDateTime;

  /// No description provided for @onlyStopsInThisPeriodOpen.
  ///
  /// In en, this message translates to:
  /// **'Only stops in this period — open View all to see them.'**
  String get onlyStopsInThisPeriodOpen;

  /// No description provided for @noMotionTripsInThisPeriod.
  ///
  /// In en, this message translates to:
  /// **'No motion trips in this period.'**
  String get noMotionTripsInThisPeriod;

  /// No description provided for @trip.
  ///
  /// In en, this message translates to:
  /// **'trip'**
  String get trip;

  /// No description provided for @trips2.
  ///
  /// In en, this message translates to:
  /// **'trips'**
  String get trips2;

  /// No description provided for @receiptSavedOfflineWillUploadWhen.
  ///
  /// In en, this message translates to:
  /// **'Receipt saved offline — will upload when online'**
  String get receiptSavedOfflineWillUploadWhen;

  /// No description provided for @fuelReceiptUploaded.
  ///
  /// In en, this message translates to:
  /// **'Fuel receipt uploaded'**
  String get fuelReceiptUploaded;

  /// No description provided for @saving.
  ///
  /// In en, this message translates to:
  /// **'Saving…'**
  String get saving;

  /// No description provided for @submitPumpOrder.
  ///
  /// In en, this message translates to:
  /// **'Submit pump order'**
  String get submitPumpOrder;

  /// No description provided for @scanning.
  ///
  /// In en, this message translates to:
  /// **'Scanning…'**
  String get scanning;

  /// No description provided for @scanReceiptOcr.
  ///
  /// In en, this message translates to:
  /// **'Scan receipt (OCR)'**
  String get scanReceiptOcr;

  /// No description provided for @enterLiters.
  ///
  /// In en, this message translates to:
  /// **'Enter liters'**
  String get enterLiters;

  /// No description provided for @alerts2.
  ///
  /// In en, this message translates to:
  /// **'Alerts: {p0}'**
  String alerts2(Object p0);

  /// No description provided for @alertsOffEditZoneToEnable.
  ///
  /// In en, this message translates to:
  /// **'Alerts off — edit the zone to enable enter/exit alerts.'**
  String get alertsOffEditZoneToEnable;

  /// No description provided for @inside.
  ///
  /// In en, this message translates to:
  /// **'Inside'**
  String get inside;

  /// No description provided for @outside.
  ///
  /// In en, this message translates to:
  /// **'Outside'**
  String get outside;

  /// No description provided for @zoneNameIsRequired.
  ///
  /// In en, this message translates to:
  /// **'Zone name is required.'**
  String get zoneNameIsRequired;

  /// No description provided for @noneSelectedZoneWillNotBe.
  ///
  /// In en, this message translates to:
  /// **'None selected — zone will not be monitored.'**
  String get noneSelectedZoneWillNotBe;

  /// No description provided for @selected.
  ///
  /// In en, this message translates to:
  /// **'{p0} selected'**
  String selected(Object p0);

  /// No description provided for @selectAll.
  ///
  /// In en, this message translates to:
  /// **'Select all'**
  String get selectAll;

  /// No description provided for @mapView.
  ///
  /// In en, this message translates to:
  /// **'Map view'**
  String get mapView;

  /// No description provided for @listView.
  ///
  /// In en, this message translates to:
  /// **'List view'**
  String get listView;

  /// No description provided for @adjustFiltersOrTapNewZone.
  ///
  /// In en, this message translates to:
  /// **'Adjust the filters or tap \"New zone\" to draw one.'**
  String get adjustFiltersOrTapNewZone;

  /// No description provided for @adjustFiltersOrAskAdminTo.
  ///
  /// In en, this message translates to:
  /// **'Adjust the filters, or ask an admin to create zones.'**
  String get adjustFiltersOrAskAdminTo;

  /// No description provided for @inspectionSavedOfflineWillSyncWhen.
  ///
  /// In en, this message translates to:
  /// **'Inspection saved offline — will sync when online'**
  String get inspectionSavedOfflineWillSyncWhen;

  /// No description provided for @inspectionSubmitted.
  ///
  /// In en, this message translates to:
  /// **'Inspection submitted'**
  String get inspectionSubmitted;

  /// No description provided for @selectVehicle2.
  ///
  /// In en, this message translates to:
  /// **'Select vehicle'**
  String get selectVehicle2;

  /// No description provided for @unread.
  ///
  /// In en, this message translates to:
  /// **'Unread ({p0})'**
  String unread(Object p0);

  /// No description provided for @unread2.
  ///
  /// In en, this message translates to:
  /// **'Unread'**
  String get unread2;

  /// No description provided for @customer2.
  ///
  /// In en, this message translates to:
  /// **'Customer'**
  String get customer2;

  /// No description provided for @noTripsMatchThisFilter.
  ///
  /// In en, this message translates to:
  /// **'No trips match this filter'**
  String get noTripsMatchThisFilter;

  /// No description provided for @scoreRankOf.
  ///
  /// In en, this message translates to:
  /// **'Score {p0} · Rank #{p1} of {p2}'**
  String scoreRankOf(Object p0, Object p1, Object p2);

  /// No description provided for @score.
  ///
  /// In en, this message translates to:
  /// **'Score {p0} · {p1}'**
  String score(Object p0, Object p1);

  /// No description provided for @areYouSureYouWantTo.
  ///
  /// In en, this message translates to:
  /// **'Are you sure you want to sign out?\n\n{p0}'**
  String areYouSureYouWantTo(Object p0);

  /// No description provided for @platformRole2.
  ///
  /// In en, this message translates to:
  /// **', platform role {p0}'**
  String platformRole2(Object p0);

  /// No description provided for @profilePhoto.
  ///
  /// In en, this message translates to:
  /// **'Profile photo'**
  String get profilePhoto;

  /// No description provided for @avatarInitials.
  ///
  /// In en, this message translates to:
  /// **'Avatar initials {p0}'**
  String avatarInitials(Object p0);

  /// No description provided for @organization.
  ///
  /// In en, this message translates to:
  /// **'Organization #{p0}'**
  String organization(Object p0);

  /// No description provided for @rows.
  ///
  /// In en, this message translates to:
  /// **'{p0} · {p1} rows'**
  String rows(Object p0, Object p1);

  /// No description provided for @rows2.
  ///
  /// In en, this message translates to:
  /// **'{p0} rows'**
  String rows2(Object p0);

  /// No description provided for @blockedOnThisDevice.
  ///
  /// In en, this message translates to:
  /// **'Blocked on this device'**
  String get blockedOnThisDevice;

  /// No description provided for @deviceOk.
  ///
  /// In en, this message translates to:
  /// **'Device OK'**
  String get deviceOk;

  /// No description provided for @productionPolicyPreventsUseUntilIssues.
  ///
  /// In en, this message translates to:
  /// **'Production policy prevents use until issues are resolved'**
  String get productionPolicyPreventsUseUntilIssues;

  /// No description provided for @integrityChecksPassedForCurrentPolicy.
  ///
  /// In en, this message translates to:
  /// **'Integrity checks passed for current policy'**
  String get integrityChecksPassedForCurrentPolicy;

  /// No description provided for @sendDetailsToSupport.
  ///
  /// In en, this message translates to:
  /// **'Send details to support'**
  String get sendDetailsToSupport;

  /// No description provided for @emailUnavailableAskYourAdministrator.
  ///
  /// In en, this message translates to:
  /// **'Email unavailable — ask your administrator'**
  String get emailUnavailableAskYourAdministrator;

  /// No description provided for @permissionsAndTrackingStatus.
  ///
  /// In en, this message translates to:
  /// **'Permissions and tracking status'**
  String get permissionsAndTrackingStatus;

  /// No description provided for @howLocationIsUsedForTrips.
  ///
  /// In en, this message translates to:
  /// **'How location is used for trips'**
  String get howLocationIsUsedForTrips;

  /// No description provided for @viewQueueRetryFailedItems.
  ///
  /// In en, this message translates to:
  /// **'View queue, retry failed items'**
  String get viewQueueRetryFailedItems;

  /// No description provided for @howOfflineActionsSync.
  ///
  /// In en, this message translates to:
  /// **'How offline actions sync'**
  String get howOfflineActionsSync;

  /// No description provided for @notTracking.
  ///
  /// In en, this message translates to:
  /// **'Not tracking'**
  String get notTracking;

  /// No description provided for @company.
  ///
  /// In en, this message translates to:
  /// **'Company #{p0}'**
  String company(Object p0);

  /// No description provided for @couldNotEnableNotificationsAllowPermission.
  ///
  /// In en, this message translates to:
  /// **'Could not enable notifications. Allow permission in system Settings, or add android/app/google-services.json and rebuild.'**
  String get couldNotEnableNotificationsAllowPermission;

  /// No description provided for @never.
  ///
  /// In en, this message translates to:
  /// **'Never'**
  String get never;

  /// No description provided for @syncing.
  ///
  /// In en, this message translates to:
  /// **'Syncing…'**
  String get syncing;

  /// No description provided for @synchronizationInProgress.
  ///
  /// In en, this message translates to:
  /// **'Synchronization in progress'**
  String get synchronizationInProgress;

  /// No description provided for @trackingActive.
  ///
  /// In en, this message translates to:
  /// **'Tracking active'**
  String get trackingActive;

  /// No description provided for @enterCurrentPassword.
  ///
  /// In en, this message translates to:
  /// **'Enter current password'**
  String get enterCurrentPassword;

  /// No description provided for @enterNewPassword.
  ///
  /// In en, this message translates to:
  /// **'Enter new password'**
  String get enterNewPassword;

  /// No description provided for @minimum8Characters.
  ///
  /// In en, this message translates to:
  /// **'Minimum 8 characters'**
  String get minimum8Characters;

  /// No description provided for @noDriverSettlementsYet.
  ///
  /// In en, this message translates to:
  /// **'No driver settlements yet'**
  String get noDriverSettlementsYet;

  /// No description provided for @generateDraftsInErpSettlementsThis.
  ///
  /// In en, this message translates to:
  /// **'Generate drafts in ERP Settlements — this list is payables visibility only.'**
  String get generateDraftsInErpSettlementsThis;

  /// No description provided for @settlementsWillAppearHereWhenPayroll.
  ///
  /// In en, this message translates to:
  /// **'Settlements will appear here when payroll drafts are generated.'**
  String get settlementsWillAppearHereWhenPayroll;

  /// No description provided for @noTripsYet.
  ///
  /// In en, this message translates to:
  /// **'No trips yet'**
  String get noTripsYet;

  /// No description provided for @noMatchingTrips.
  ///
  /// In en, this message translates to:
  /// **'No matching trips'**
  String get noMatchingTrips;

  /// No description provided for @assignedTripsWillShowUpHere.
  ///
  /// In en, this message translates to:
  /// **'Assigned trips will show up here when dispatch sends them.'**
  String get assignedTripsWillShowUpHere;

  /// No description provided for @tryDifferentSearch.
  ///
  /// In en, this message translates to:
  /// **'Try a different search.'**
  String get tryDifferentSearch;

  /// No description provided for @sosSentToDispatch.
  ///
  /// In en, this message translates to:
  /// **'SOS sent to dispatch.'**
  String get sosSentToDispatch;

  /// No description provided for @sent.
  ///
  /// In en, this message translates to:
  /// **'Sent ({p0}).'**
  String sent(Object p0);

  /// No description provided for @listening.
  ///
  /// In en, this message translates to:
  /// **'Listening…'**
  String get listening;

  /// No description provided for @tapToSpeak.
  ///
  /// In en, this message translates to:
  /// **'Tap to speak'**
  String get tapToSpeak;

  /// No description provided for @sending.
  ///
  /// In en, this message translates to:
  /// **'Sending…'**
  String get sending;

  /// No description provided for @sendToDispatch.
  ///
  /// In en, this message translates to:
  /// **'Send to dispatch'**
  String get sendToDispatch;

  /// No description provided for @tryAgain.
  ///
  /// In en, this message translates to:
  /// **'Try again'**
  String get tryAgain;

  /// No description provided for @vehicles.
  ///
  /// In en, this message translates to:
  /// **'Vehicles'**
  String get vehicles;

  /// No description provided for @trips.
  ///
  /// In en, this message translates to:
  /// **'Trips'**
  String get trips;

  /// No description provided for @more.
  ///
  /// In en, this message translates to:
  /// **'More'**
  String get more;

  /// No description provided for @inbox.
  ///
  /// In en, this message translates to:
  /// **'Inbox'**
  String get inbox;

  /// No description provided for @profile.
  ///
  /// In en, this message translates to:
  /// **'Profile'**
  String get profile;

  /// No description provided for @drivers.
  ///
  /// In en, this message translates to:
  /// **'Drivers'**
  String get drivers;

  /// No description provided for @bookings.
  ///
  /// In en, this message translates to:
  /// **'Bookings'**
  String get bookings;

  /// No description provided for @map.
  ///
  /// In en, this message translates to:
  /// **'Map'**
  String get map;

  /// No description provided for @fuel.
  ///
  /// In en, this message translates to:
  /// **'Fuel'**
  String get fuel;

  /// No description provided for @alerts.
  ///
  /// In en, this message translates to:
  /// **'Alerts'**
  String get alerts;

  /// No description provided for @finance.
  ///
  /// In en, this message translates to:
  /// **'Finance'**
  String get finance;

  /// No description provided for @reports.
  ///
  /// In en, this message translates to:
  /// **'Reports'**
  String get reports;

  /// No description provided for @users.
  ///
  /// In en, this message translates to:
  /// **'Users'**
  String get users;

  /// No description provided for @fuelAnalytics.
  ///
  /// In en, this message translates to:
  /// **'Fuel analytics'**
  String get fuelAnalytics;

  /// No description provided for @assignments.
  ///
  /// In en, this message translates to:
  /// **'Assignments'**
  String get assignments;

  /// No description provided for @maintenance.
  ///
  /// In en, this message translates to:
  /// **'Maintenance'**
  String get maintenance;

  /// No description provided for @geofences.
  ///
  /// In en, this message translates to:
  /// **'Geofences'**
  String get geofences;

  /// No description provided for @parking.
  ///
  /// In en, this message translates to:
  /// **'Parking'**
  String get parking;

  /// No description provided for @gpsTrips.
  ///
  /// In en, this message translates to:
  /// **'GPS trips'**
  String get gpsTrips;

  /// No description provided for @gpsCommands.
  ///
  /// In en, this message translates to:
  /// **'GPS commands'**
  String get gpsCommands;

  /// No description provided for @incidentCenter.
  ///
  /// In en, this message translates to:
  /// **'Incident center'**
  String get incidentCenter;

  /// No description provided for @mileage.
  ///
  /// In en, this message translates to:
  /// **'Mileage'**
  String get mileage;

  /// No description provided for @fleetAlerts.
  ///
  /// In en, this message translates to:
  /// **'Fleet Alerts'**
  String get fleetAlerts;

  /// No description provided for @myEarnings.
  ///
  /// In en, this message translates to:
  /// **'My earnings'**
  String get myEarnings;

  /// No description provided for @settlements.
  ///
  /// In en, this message translates to:
  /// **'Settlements'**
  String get settlements;

  /// No description provided for @help.
  ///
  /// In en, this message translates to:
  /// **'Help'**
  String get help;

  /// No description provided for @fleetLiveMap.
  ///
  /// In en, this message translates to:
  /// **'Fleet live map'**
  String get fleetLiveMap;

  /// No description provided for @myTracking.
  ///
  /// In en, this message translates to:
  /// **'My tracking'**
  String get myTracking;

  /// No description provided for @documents.
  ///
  /// In en, this message translates to:
  /// **'Documents'**
  String get documents;

  /// No description provided for @inspection.
  ///
  /// In en, this message translates to:
  /// **'Inspection'**
  String get inspection;

  /// No description provided for @earnings.
  ///
  /// In en, this message translates to:
  /// **'Earnings'**
  String get earnings;

  /// No description provided for @myPerformance.
  ///
  /// In en, this message translates to:
  /// **'My performance'**
  String get myPerformance;

  /// No description provided for @timeline.
  ///
  /// In en, this message translates to:
  /// **'Timeline'**
  String get timeline;

  /// No description provided for @fatigueCheck.
  ///
  /// In en, this message translates to:
  /// **'Fatigue check'**
  String get fatigueCheck;

  /// No description provided for @aiAssistant.
  ///
  /// In en, this message translates to:
  /// **'AI Assistant'**
  String get aiAssistant;

  /// No description provided for @aiInsights.
  ///
  /// In en, this message translates to:
  /// **'AI insights'**
  String get aiInsights;

  /// No description provided for @support.
  ///
  /// In en, this message translates to:
  /// **'Support'**
  String get support;

  /// No description provided for @about.
  ///
  /// In en, this message translates to:
  /// **'About'**
  String get about;

  /// No description provided for @debugTipBlockemulatorsEnv.
  ///
  /// In en, this message translates to:
  /// **'Debug tip: blockEmulators={p0} ENV={p1}'**
  String debugTipBlockemulatorsEnv(Object p0, Object p1);

  /// No description provided for @recheck.
  ///
  /// In en, this message translates to:
  /// **'Recheck'**
  String get recheck;

  /// No description provided for @criticalAlerts.
  ///
  /// In en, this message translates to:
  /// **'Critical alerts'**
  String get criticalAlerts;

  /// No description provided for @overSpeeding.
  ///
  /// In en, this message translates to:
  /// **'Over speeding'**
  String get overSpeeding;

  /// No description provided for @tryAsking.
  ///
  /// In en, this message translates to:
  /// **'Try asking'**
  String get tryAsking;

  /// No description provided for @shuffleSuggestions.
  ///
  /// In en, this message translates to:
  /// **'Shuffle suggestions'**
  String get shuffleSuggestions;

  /// No description provided for @howCanIHelpYouToday.
  ///
  /// In en, this message translates to:
  /// **'How can I help you today?'**
  String get howCanIHelpYouToday;

  /// No description provided for @askAnythingAboutYourFleetVehicles.
  ///
  /// In en, this message translates to:
  /// **'Ask anything about your fleet, vehicles, trips, drivers, alerts, or reports.'**
  String get askAnythingAboutYourFleetVehicles;

  /// No description provided for @sheikhgo.
  ///
  /// In en, this message translates to:
  /// **'SheikhGo'**
  String get sheikhgo;

  /// No description provided for @beta.
  ///
  /// In en, this message translates to:
  /// **'Beta'**
  String get beta;

  /// No description provided for @fleetSummary.
  ///
  /// In en, this message translates to:
  /// **'Fleet summary'**
  String get fleetSummary;

  /// No description provided for @vehicles2.
  ///
  /// In en, this message translates to:
  /// **'{p0} vehicles'**
  String vehicles2(Object p0);

  /// No description provided for @moving.
  ///
  /// In en, this message translates to:
  /// **'Moving'**
  String get moving;

  /// No description provided for @idle.
  ///
  /// In en, this message translates to:
  /// **'Idle'**
  String get idle;

  /// No description provided for @clearFilters.
  ///
  /// In en, this message translates to:
  /// **'Clear Filters'**
  String get clearFilters;

  /// No description provided for @allClear.
  ///
  /// In en, this message translates to:
  /// **'All Clear!'**
  String get allClear;

  /// No description provided for @noResolvedAlerts.
  ///
  /// In en, this message translates to:
  /// **'No resolved alerts'**
  String get noResolvedAlerts;

  /// No description provided for @noAlerts.
  ///
  /// In en, this message translates to:
  /// **'No {p0} Alerts'**
  String noAlerts(Object p0);

  /// No description provided for @noMatchingAlerts.
  ///
  /// In en, this message translates to:
  /// **'No matching alerts'**
  String get noMatchingAlerts;

  /// No description provided for @critical.
  ///
  /// In en, this message translates to:
  /// **'Critical ({p0})'**
  String critical(Object p0);

  /// No description provided for @warning.
  ///
  /// In en, this message translates to:
  /// **'Warning ({p0})'**
  String warning(Object p0);

  /// No description provided for @info.
  ///
  /// In en, this message translates to:
  /// **'Info ({p0})'**
  String info(Object p0);

  /// No description provided for @back.
  ///
  /// In en, this message translates to:
  /// **'Back'**
  String get back;

  /// No description provided for @vehicles3.
  ///
  /// In en, this message translates to:
  /// **'{p0} • {p1} vehicles'**
  String vehicles3(Object p0, Object p1);

  /// No description provided for @noGpsCoordinatesForThisIncident.
  ///
  /// In en, this message translates to:
  /// **'No GPS coordinates for this incident.'**
  String get noGpsCoordinatesForThisIncident;

  /// No description provided for @geofence.
  ///
  /// In en, this message translates to:
  /// **'Geofence: {p0}'**
  String geofence(Object p0);

  /// No description provided for @telemetry.
  ///
  /// In en, this message translates to:
  /// **'Telemetry'**
  String get telemetry;

  /// No description provided for @speedRecorded.
  ///
  /// In en, this message translates to:
  /// **'Speed recorded'**
  String get speedRecorded;

  /// No description provided for @speedLimit.
  ///
  /// In en, this message translates to:
  /// **'Speed limit'**
  String get speedLimit;

  /// No description provided for @coordinates.
  ///
  /// In en, this message translates to:
  /// **'Coordinates'**
  String get coordinates;

  /// No description provided for @detected.
  ///
  /// In en, this message translates to:
  /// **'Detected'**
  String get detected;

  /// No description provided for @vehicleDriver.
  ///
  /// In en, this message translates to:
  /// **'Vehicle & driver'**
  String get vehicleDriver;

  /// No description provided for @incidentTimeline.
  ///
  /// In en, this message translates to:
  /// **'Incident timeline'**
  String get incidentTimeline;

  /// No description provided for @priorNotes.
  ///
  /// In en, this message translates to:
  /// **'Prior notes: {p0}'**
  String priorNotes(Object p0);

  /// No description provided for @dispatcherResolution.
  ///
  /// In en, this message translates to:
  /// **'Dispatcher resolution'**
  String get dispatcherResolution;

  /// No description provided for @resolutionNotes.
  ///
  /// In en, this message translates to:
  /// **'Resolution notes'**
  String get resolutionNotes;

  /// No description provided for @assignedToAssignmentIsIndependentOf.
  ///
  /// In en, this message translates to:
  /// **'Assigned to {p0}{p1} — assignment is independent of acknowledgement.'**
  String assignedToAssignmentIsIndependentOf(Object p0, Object p1);

  /// No description provided for @acknowledge.
  ///
  /// In en, this message translates to:
  /// **'Acknowledge'**
  String get acknowledge;

  /// No description provided for @assignAlert.
  ///
  /// In en, this message translates to:
  /// **'Assign alert'**
  String get assignAlert;

  /// No description provided for @assigneeName.
  ///
  /// In en, this message translates to:
  /// **'Assignee name'**
  String get assigneeName;

  /// No description provided for @eGSara.
  ///
  /// In en, this message translates to:
  /// **'e.g. Sara'**
  String get eGSara;

  /// No description provided for @assign.
  ///
  /// In en, this message translates to:
  /// **'Assign'**
  String get assign;

  /// No description provided for @assignedTo.
  ///
  /// In en, this message translates to:
  /// **'Assigned to {p0}'**
  String assignedTo(Object p0);

  /// No description provided for @resolve.
  ///
  /// In en, this message translates to:
  /// **'Resolve'**
  String get resolve;

  /// No description provided for @archive.
  ///
  /// In en, this message translates to:
  /// **'Archive'**
  String get archive;

  /// No description provided for @alert.
  ///
  /// In en, this message translates to:
  /// **'Alert'**
  String get alert;

  /// No description provided for @forgotPassword.
  ///
  /// In en, this message translates to:
  /// **'Forgot password'**
  String get forgotPassword;

  /// No description provided for @resetViaPhone.
  ///
  /// In en, this message translates to:
  /// **'Reset via phone'**
  String get resetViaPhone;

  /// No description provided for @enterPhoneNumberOnYourDriver.
  ///
  /// In en, this message translates to:
  /// **'Enter the phone number on your driver account. If it matches, we send a reset code.'**
  String get enterPhoneNumberOnYourDriver;

  /// No description provided for @phone.
  ///
  /// In en, this message translates to:
  /// **'Phone'**
  String get phone;

  /// No description provided for @sendResetCode.
  ///
  /// In en, this message translates to:
  /// **'Send reset code'**
  String get sendResetCode;

  /// No description provided for @backToLogin.
  ///
  /// In en, this message translates to:
  /// **'Back to login'**
  String get backToLogin;

  /// No description provided for @passwordUpdatedSignInWithYour.
  ///
  /// In en, this message translates to:
  /// **'Password updated. Sign in with your new password.'**
  String get passwordUpdatedSignInWithYour;

  /// No description provided for @resetPassword.
  ///
  /// In en, this message translates to:
  /// **'Reset password'**
  String get resetPassword;

  /// No description provided for @chooseNewPassword.
  ///
  /// In en, this message translates to:
  /// **'Choose a new password'**
  String get chooseNewPassword;

  /// No description provided for @enterResetCodeFromSmsAnd.
  ///
  /// In en, this message translates to:
  /// **'Enter the reset code from SMS and choose a new password.'**
  String get enterResetCodeFromSmsAnd;

  /// No description provided for @resetCode.
  ///
  /// In en, this message translates to:
  /// **'Reset code'**
  String get resetCode;

  /// No description provided for @newPassword.
  ///
  /// In en, this message translates to:
  /// **'New password'**
  String get newPassword;

  /// No description provided for @confirmPassword.
  ///
  /// In en, this message translates to:
  /// **'Confirm password'**
  String get confirmPassword;

  /// No description provided for @updatePassword.
  ///
  /// In en, this message translates to:
  /// **'Update password'**
  String get updatePassword;

  /// No description provided for @sessionExpired.
  ///
  /// In en, this message translates to:
  /// **'Session expired'**
  String get sessionExpired;

  /// No description provided for @yourSignInExpiredOrIs.
  ///
  /// In en, this message translates to:
  /// **'Your sign-in expired or is no longer valid. Sign in again to continue monitoring the fleet.'**
  String get yourSignInExpiredOrIs;

  /// No description provided for @signInAgain.
  ///
  /// In en, this message translates to:
  /// **'Sign in again'**
  String get signInAgain;

  /// No description provided for @driverAssigned.
  ///
  /// In en, this message translates to:
  /// **'Driver assigned'**
  String get driverAssigned;

  /// No description provided for @vehicleAssigned.
  ///
  /// In en, this message translates to:
  /// **'Vehicle assigned'**
  String get vehicleAssigned;

  /// No description provided for @tripCreated.
  ///
  /// In en, this message translates to:
  /// **'Trip created'**
  String get tripCreated;

  /// No description provided for @bookingConfirmed.
  ///
  /// In en, this message translates to:
  /// **'Booking confirmed'**
  String get bookingConfirmed;

  /// No description provided for @bookingDetail.
  ///
  /// In en, this message translates to:
  /// **'Booking detail'**
  String get bookingDetail;

  /// No description provided for @confirmBooking.
  ///
  /// In en, this message translates to:
  /// **'Confirm booking'**
  String get confirmBooking;

  /// No description provided for @driver.
  ///
  /// In en, this message translates to:
  /// **'Driver'**
  String get driver;

  /// No description provided for @createOpsTrip.
  ///
  /// In en, this message translates to:
  /// **'Create ops trip'**
  String get createOpsTrip;

  /// No description provided for @dispatchQueue.
  ///
  /// In en, this message translates to:
  /// **'Dispatch queue'**
  String get dispatchQueue;

  /// No description provided for @searchBookingCustomerRoute.
  ///
  /// In en, this message translates to:
  /// **'Search booking, customer, route…'**
  String get searchBookingCustomerRoute;

  /// No description provided for @noBookingsInQueue.
  ///
  /// In en, this message translates to:
  /// **'No bookings in queue'**
  String get noBookingsInQueue;

  /// No description provided for @newOrFilteredBookingsWillAppear.
  ///
  /// In en, this message translates to:
  /// **'New or filtered bookings will appear here when created.'**
  String get newOrFilteredBookingsWillAppear;

  /// No description provided for @assignDriver.
  ///
  /// In en, this message translates to:
  /// **'Assign driver'**
  String get assignDriver;

  /// No description provided for @noDriversAvailable.
  ///
  /// In en, this message translates to:
  /// **'No drivers available'**
  String get noDriversAvailable;

  /// No description provided for @vehicleAlreadyAssigned.
  ///
  /// In en, this message translates to:
  /// **'Vehicle already assigned'**
  String get vehicleAlreadyAssigned;

  /// No description provided for @isAssignedToReassigningWillTransfer.
  ///
  /// In en, this message translates to:
  /// **'{p0} ({p1}) is assigned to {p2}. Reassigning will transfer this vehicle to the selected driver.'**
  String isAssignedToReassigningWillTransfer(Object p0, Object p1, Object p2);

  /// No description provided for @transfer.
  ///
  /// In en, this message translates to:
  /// **'Transfer'**
  String get transfer;

  /// No description provided for @assignVehicle.
  ///
  /// In en, this message translates to:
  /// **'Assign vehicle'**
  String get assignVehicle;

  /// No description provided for @noVehiclesAvailable.
  ///
  /// In en, this message translates to:
  /// **'No vehicles available'**
  String get noVehiclesAvailable;

  /// No description provided for @todaySTrips.
  ///
  /// In en, this message translates to:
  /// **'Today\'s Trips'**
  String get todaySTrips;

  /// No description provided for @completed.
  ///
  /// In en, this message translates to:
  /// **'Completed'**
  String get completed;

  /// No description provided for @remaining.
  ///
  /// In en, this message translates to:
  /// **'Remaining'**
  String get remaining;

  /// No description provided for @licSoon.
  ///
  /// In en, this message translates to:
  /// **'Lic. soon'**
  String get licSoon;

  /// No description provided for @licExpired.
  ///
  /// In en, this message translates to:
  /// **'Lic. expired'**
  String get licExpired;

  /// No description provided for @fuelMo.
  ///
  /// In en, this message translates to:
  /// **'Fuel (mo)'**
  String get fuelMo;

  /// No description provided for @maintMo.
  ///
  /// In en, this message translates to:
  /// **'Maint. (mo)'**
  String get maintMo;

  /// No description provided for @fuelToday.
  ///
  /// In en, this message translates to:
  /// **'Fuel today'**
  String get fuelToday;

  /// No description provided for @recentActivity.
  ///
  /// In en, this message translates to:
  /// **'Recent Activity'**
  String get recentActivity;

  /// No description provided for @refresh.
  ///
  /// In en, this message translates to:
  /// **'Refresh'**
  String get refresh;

  /// No description provided for @loadingActivity.
  ///
  /// In en, this message translates to:
  /// **'Loading activity…'**
  String get loadingActivity;

  /// No description provided for @noRecentActivityYet.
  ///
  /// In en, this message translates to:
  /// **'No recent activity yet'**
  String get noRecentActivityYet;

  /// No description provided for @tracking.
  ///
  /// In en, this message translates to:
  /// **'Tracking'**
  String get tracking;

  /// No description provided for @voice.
  ///
  /// In en, this message translates to:
  /// **'Voice'**
  String get voice;

  /// No description provided for @liveMap.
  ///
  /// In en, this message translates to:
  /// **'Live Map'**
  String get liveMap;

  /// No description provided for @docs.
  ///
  /// In en, this message translates to:
  /// **'Docs'**
  String get docs;

  /// No description provided for @serverUnavailableCheckYourConnectionAnd.
  ///
  /// In en, this message translates to:
  /// **'Server unavailable — check your connection and pull to refresh.'**
  String get serverUnavailableCheckYourConnectionAnd;

  /// No description provided for @viewYourTripAndAttendanceTimeline.
  ///
  /// In en, this message translates to:
  /// **'View your trip and attendance timeline'**
  String get viewYourTripAndAttendanceTimeline;

  /// No description provided for @createTrip.
  ///
  /// In en, this message translates to:
  /// **'Create Trip'**
  String get createTrip;

  /// No description provided for @assignVehicle2.
  ///
  /// In en, this message translates to:
  /// **'Assign Vehicle'**
  String get assignVehicle2;

  /// No description provided for @liveTrips.
  ///
  /// In en, this message translates to:
  /// **'Live trips'**
  String get liveTrips;

  /// No description provided for @availableDrivers.
  ///
  /// In en, this message translates to:
  /// **'Available drivers'**
  String get availableDrivers;

  /// No description provided for @delayed.
  ///
  /// In en, this message translates to:
  /// **'Delayed'**
  String get delayed;

  /// No description provided for @onDuty.
  ///
  /// In en, this message translates to:
  /// **'On Duty'**
  String get onDuty;

  /// No description provided for @tripsToday.
  ///
  /// In en, this message translates to:
  /// **'Trips Today'**
  String get tripsToday;

  /// No description provided for @vehicles4.
  ///
  /// In en, this message translates to:
  /// **'{p0} Vehicles'**
  String vehicles4(Object p0);

  /// No description provided for @onlineTapToOpenMap.
  ///
  /// In en, this message translates to:
  /// **'{p0} online · tap to open map'**
  String onlineTapToOpenMap(Object p0);

  /// No description provided for @searchVehiclesDriversTripsBookings.
  ///
  /// In en, this message translates to:
  /// **'Search vehicles, drivers, trips, bookings...'**
  String get searchVehiclesDriversTripsBookings;

  /// No description provided for @plateDriverTripBooking.
  ///
  /// In en, this message translates to:
  /// **'Plate, driver, trip, booking…'**
  String get plateDriverTripBooking;

  /// No description provided for @viewFleet.
  ///
  /// In en, this message translates to:
  /// **'View fleet'**
  String get viewFleet;

  /// No description provided for @noVehiclesFlaggedRightNow.
  ///
  /// In en, this message translates to:
  /// **'No vehicles flagged right now'**
  String get noVehiclesFlaggedRightNow;

  /// No description provided for @activeCompany.
  ///
  /// In en, this message translates to:
  /// **'Active company'**
  String get activeCompany;

  /// No description provided for @branch.
  ///
  /// In en, this message translates to:
  /// **'Branch · {p0}'**
  String branch(Object p0);

  /// No description provided for @companySwitchingIsManagedFromYour.
  ///
  /// In en, this message translates to:
  /// **'Company switching is managed from your organization settings.'**
  String get companySwitchingIsManagedFromYour;

  /// No description provided for @platformAdminShowingThisTenantS.
  ///
  /// In en, this message translates to:
  /// **'Platform admin — showing this tenant’s operational view. Multi-tenant KPIs come in a later release.'**
  String get platformAdminShowingThisTenantS;

  /// No description provided for @fleetActivity.
  ///
  /// In en, this message translates to:
  /// **'Fleet Activity'**
  String get fleetActivity;

  /// No description provided for @viewReport.
  ///
  /// In en, this message translates to:
  /// **'View Report'**
  String get viewReport;

  /// No description provided for @totalVehicles.
  ///
  /// In en, this message translates to:
  /// **'Total Vehicles'**
  String get totalVehicles;

  /// No description provided for @updated.
  ///
  /// In en, this message translates to:
  /// **'Updated {p0}'**
  String updated(Object p0);

  /// No description provided for @noVehiclesInFleet.
  ///
  /// In en, this message translates to:
  /// **'No vehicles in fleet'**
  String get noVehiclesInFleet;

  /// No description provided for @addVehiclesToSeeLiveGps.
  ///
  /// In en, this message translates to:
  /// **'Add vehicles to see live GPS health and tracking data.'**
  String get addVehiclesToSeeLiveGps;

  /// No description provided for @liveFleetMap.
  ///
  /// In en, this message translates to:
  /// **'Live Fleet Map'**
  String get liveFleetMap;

  /// No description provided for @openMap.
  ///
  /// In en, this message translates to:
  /// **'Open Map'**
  String get openMap;

  /// No description provided for @movingIdle.
  ///
  /// In en, this message translates to:
  /// **'{p0} moving · {p1} idle'**
  String movingIdle(Object p0, Object p1);

  /// No description provided for @noLivePositionsYet.
  ///
  /// In en, this message translates to:
  /// **'No live positions yet'**
  String get noLivePositionsYet;

  /// No description provided for @aiCopilot.
  ///
  /// In en, this message translates to:
  /// **'AI Copilot'**
  String get aiCopilot;

  /// No description provided for @askAboutVehiclesTripsOrAlerts.
  ///
  /// In en, this message translates to:
  /// **'Ask about vehicles, trips, or alerts…'**
  String get askAboutVehiclesTripsOrAlerts;

  /// No description provided for @askAi.
  ///
  /// In en, this message translates to:
  /// **'Ask AI'**
  String get askAi;

  /// No description provided for @alertsRequiringAttention.
  ///
  /// In en, this message translates to:
  /// **'Alerts Requiring Attention'**
  String get alertsRequiringAttention;

  /// No description provided for @noOpenAlertsRequiringAttention.
  ///
  /// In en, this message translates to:
  /// **'No open alerts requiring attention'**
  String get noOpenAlertsRequiringAttention;

  /// No description provided for @fuelToday2.
  ///
  /// In en, this message translates to:
  /// **'Fuel (Today)'**
  String get fuelToday2;

  /// No description provided for @driverAttendance.
  ///
  /// In en, this message translates to:
  /// **'Driver Attendance'**
  String get driverAttendance;

  /// No description provided for @earningsThisWeek.
  ///
  /// In en, this message translates to:
  /// **'Earnings this week'**
  String get earningsThisWeek;

  /// No description provided for @monthlyFuel.
  ///
  /// In en, this message translates to:
  /// **'Monthly Fuel'**
  String get monthlyFuel;

  /// No description provided for @today.
  ///
  /// In en, this message translates to:
  /// **'Today\n{p0}'**
  String today(Object p0);

  /// No description provided for @efficiency.
  ///
  /// In en, this message translates to:
  /// **'Efficiency\n{p0}'**
  String efficiency(Object p0);

  /// No description provided for @litersL.
  ///
  /// In en, this message translates to:
  /// **'Liters\n{p0} L'**
  String litersL(Object p0);

  /// No description provided for @noLiveTripsRightNow.
  ///
  /// In en, this message translates to:
  /// **'No live trips right now'**
  String get noLiveTripsRightNow;

  /// No description provided for @allScheduledTripsHaveDriverAnd.
  ///
  /// In en, this message translates to:
  /// **'All scheduled trips have driver and vehicle'**
  String get allScheduledTripsHaveDriverAnd;

  /// No description provided for @viewAll.
  ///
  /// In en, this message translates to:
  /// **'View all'**
  String get viewAll;

  /// No description provided for @cnicOnFile.
  ///
  /// In en, this message translates to:
  /// **'CNIC on file: {p0}'**
  String cnicOnFile(Object p0);

  /// No description provided for @driverDocuments.
  ///
  /// In en, this message translates to:
  /// **'Driver documents'**
  String get driverDocuments;

  /// No description provided for @vehicleDocuments.
  ///
  /// In en, this message translates to:
  /// **'Vehicle documents'**
  String get vehicleDocuments;

  /// No description provided for @missing.
  ///
  /// In en, this message translates to:
  /// **'Missing'**
  String get missing;

  /// No description provided for @expiring.
  ///
  /// In en, this message translates to:
  /// **'Expiring'**
  String get expiring;

  /// No description provided for @expired.
  ///
  /// In en, this message translates to:
  /// **'Expired'**
  String get expired;

  /// No description provided for @preview.
  ///
  /// In en, this message translates to:
  /// **'Preview'**
  String get preview;

  /// No description provided for @assignVehicleToUpload.
  ///
  /// In en, this message translates to:
  /// **'Assign a vehicle to upload'**
  String get assignVehicleToUpload;

  /// No description provided for @couldNotOpenDocument.
  ///
  /// In en, this message translates to:
  /// **'Could not open document'**
  String get couldNotOpenDocument;

  /// No description provided for @camera.
  ///
  /// In en, this message translates to:
  /// **'Camera'**
  String get camera;

  /// No description provided for @gallery.
  ///
  /// In en, this message translates to:
  /// **'Gallery'**
  String get gallery;

  /// No description provided for @documentUploaded.
  ///
  /// In en, this message translates to:
  /// **'Document uploaded'**
  String get documentUploaded;

  /// No description provided for @reassignVehicle.
  ///
  /// In en, this message translates to:
  /// **'Reassign vehicle?'**
  String get reassignVehicle;

  /// No description provided for @replaceWithAnotherVehicle.
  ///
  /// In en, this message translates to:
  /// **'Replace {p0} with another vehicle?'**
  String replaceWithAnotherVehicle(Object p0);

  /// No description provided for @continueLabel.
  ///
  /// In en, this message translates to:
  /// **'Continue'**
  String get continueLabel;

  /// No description provided for @unassignVehicle.
  ///
  /// In en, this message translates to:
  /// **'Unassign vehicle?'**
  String get unassignVehicle;

  /// No description provided for @thisDriverWillHaveNoAssigned.
  ///
  /// In en, this message translates to:
  /// **'This driver will have no assigned vehicle.'**
  String get thisDriverWillHaveNoAssigned;

  /// No description provided for @unassign.
  ///
  /// In en, this message translates to:
  /// **'Unassign'**
  String get unassign;

  /// No description provided for @vehicleUnassigned.
  ///
  /// In en, this message translates to:
  /// **'Vehicle unassigned'**
  String get vehicleUnassigned;

  /// No description provided for @updateStatus.
  ///
  /// In en, this message translates to:
  /// **'Update status'**
  String get updateStatus;

  /// No description provided for @status2.
  ///
  /// In en, this message translates to:
  /// **'Status → {p0}'**
  String status2(Object p0);

  /// No description provided for @available.
  ///
  /// In en, this message translates to:
  /// **'Available'**
  String get available;

  /// No description provided for @onTrip.
  ///
  /// In en, this message translates to:
  /// **'On trip'**
  String get onTrip;

  /// No description provided for @offDuty.
  ///
  /// In en, this message translates to:
  /// **'Off duty'**
  String get offDuty;

  /// No description provided for @onLeave.
  ///
  /// In en, this message translates to:
  /// **'On leave'**
  String get onLeave;

  /// No description provided for @suspended.
  ///
  /// In en, this message translates to:
  /// **'Suspended'**
  String get suspended;

  /// No description provided for @documentsAndVerification.
  ///
  /// In en, this message translates to:
  /// **'Documents and verification'**
  String get documentsAndVerification;

  /// No description provided for @vehicleBranchAvailability.
  ///
  /// In en, this message translates to:
  /// **'Vehicle, branch, availability'**
  String get vehicleBranchAvailability;

  /// No description provided for @recentVehicleTransfers.
  ///
  /// In en, this message translates to:
  /// **'Recent vehicle transfers'**
  String get recentVehicleTransfers;

  /// No description provided for @assignmentHistoryUnavailable.
  ///
  /// In en, this message translates to:
  /// **'Assignment history unavailable'**
  String get assignmentHistoryUnavailable;

  /// No description provided for @noAssignmentHistoryYet.
  ///
  /// In en, this message translates to:
  /// **'No assignment history yet'**
  String get noAssignmentHistoryYet;

  /// No description provided for @performanceUnavailable.
  ///
  /// In en, this message translates to:
  /// **'Performance unavailable'**
  String get performanceUnavailable;

  /// No description provided for @noViolationsLoaded.
  ///
  /// In en, this message translates to:
  /// **'No violations loaded'**
  String get noViolationsLoaded;

  /// No description provided for @noViolationsOnRecord.
  ///
  /// In en, this message translates to:
  /// **'No violations on record'**
  String get noViolationsOnRecord;

  /// No description provided for @noAttendanceLoaded.
  ///
  /// In en, this message translates to:
  /// **'No attendance loaded'**
  String get noAttendanceLoaded;

  /// No description provided for @noDocumentsLoaded.
  ///
  /// In en, this message translates to:
  /// **'No documents loaded'**
  String get noDocumentsLoaded;

  /// No description provided for @noDocumentsOnFile.
  ///
  /// In en, this message translates to:
  /// **'No documents on file'**
  String get noDocumentsOnFile;

  /// No description provided for @licenseExpiryIsRequired.
  ///
  /// In en, this message translates to:
  /// **'License expiry is required'**
  String get licenseExpiryIsRequired;

  /// No description provided for @dateOfBirthIsRequired.
  ///
  /// In en, this message translates to:
  /// **'Date of birth is required'**
  String get dateOfBirthIsRequired;

  /// No description provided for @driverUpdated.
  ///
  /// In en, this message translates to:
  /// **'Driver updated'**
  String get driverUpdated;

  /// No description provided for @driverCreated.
  ///
  /// In en, this message translates to:
  /// **'Driver created'**
  String get driverCreated;

  /// No description provided for @firstName.
  ///
  /// In en, this message translates to:
  /// **'First name *'**
  String get firstName;

  /// No description provided for @lastName.
  ///
  /// In en, this message translates to:
  /// **'Last name *'**
  String get lastName;

  /// No description provided for @phone2.
  ///
  /// In en, this message translates to:
  /// **'Phone *'**
  String get phone2;

  /// No description provided for @email.
  ///
  /// In en, this message translates to:
  /// **'Email *'**
  String get email;

  /// No description provided for @licenseNumber.
  ///
  /// In en, this message translates to:
  /// **'License number *'**
  String get licenseNumber;

  /// No description provided for @licenseExpiry.
  ///
  /// In en, this message translates to:
  /// **'License expiry *'**
  String get licenseExpiry;

  /// No description provided for @dateOfBirth.
  ///
  /// In en, this message translates to:
  /// **'Date of birth *'**
  String get dateOfBirth;

  /// No description provided for @address.
  ///
  /// In en, this message translates to:
  /// **'Address'**
  String get address;

  /// No description provided for @emergencyContactName.
  ///
  /// In en, this message translates to:
  /// **'Emergency contact name'**
  String get emergencyContactName;

  /// No description provided for @emergencyContactPhone.
  ///
  /// In en, this message translates to:
  /// **'Emergency contact phone'**
  String get emergencyContactPhone;

  /// No description provided for @currentStatus.
  ///
  /// In en, this message translates to:
  /// **'Current status: {p0}'**
  String currentStatus(Object p0);

  /// No description provided for @addDriver.
  ///
  /// In en, this message translates to:
  /// **'Add driver'**
  String get addDriver;

  /// No description provided for @searchNamePhonePlate.
  ///
  /// In en, this message translates to:
  /// **'Search name, phone, plate…'**
  String get searchNamePhonePlate;

  /// No description provided for @noMatchingDrivers.
  ///
  /// In en, this message translates to:
  /// **'No matching drivers'**
  String get noMatchingDrivers;

  /// No description provided for @tryAnotherStatusLicenseAlertOr.
  ///
  /// In en, this message translates to:
  /// **'Try another status, license alert, or clear search.'**
  String get tryAnotherStatusLicenseAlertOr;

  /// No description provided for @clearFilters2.
  ///
  /// In en, this message translates to:
  /// **'Clear filters'**
  String get clearFilters2;

  /// No description provided for @noDriversYet.
  ///
  /// In en, this message translates to:
  /// **'No drivers yet'**
  String get noDriversYet;

  /// No description provided for @total.
  ///
  /// In en, this message translates to:
  /// **'Total'**
  String get total;

  /// No description provided for @gpsOnline.
  ///
  /// In en, this message translates to:
  /// **'GPS online'**
  String get gpsOnline;

  /// No description provided for @pending.
  ///
  /// In en, this message translates to:
  /// **'Pending'**
  String get pending;

  /// No description provided for @incidents.
  ///
  /// In en, this message translates to:
  /// **'Incidents'**
  String get incidents;

  /// No description provided for @expired2.
  ///
  /// In en, this message translates to:
  /// **'{p0} expired'**
  String expired2(Object p0);

  /// No description provided for @expiring2.
  ///
  /// In en, this message translates to:
  /// **'{p0} expiring'**
  String expiring2(Object p0);

  /// No description provided for @roster.
  ///
  /// In en, this message translates to:
  /// **'Roster'**
  String get roster;

  /// No description provided for @topDrivers.
  ///
  /// In en, this message translates to:
  /// **'Top drivers'**
  String get topDrivers;

  /// No description provided for @byRatingComplianceScore.
  ///
  /// In en, this message translates to:
  /// **'By rating / compliance score'**
  String get byRatingComplianceScore;

  /// No description provided for @top.
  ///
  /// In en, this message translates to:
  /// **'Top {p0}'**
  String top(Object p0);

  /// No description provided for @noRankingAvailableYetTopDrivers.
  ///
  /// In en, this message translates to:
  /// **'No ranking available yet. Top Drivers blend GPS safety (60%) with compliance (40%), same as ERP.'**
  String get noRankingAvailableYetTopDrivers;

  /// No description provided for @ownerEarnings.
  ///
  /// In en, this message translates to:
  /// **'Owner earnings'**
  String get ownerEarnings;

  /// No description provided for @yourRemainingShare.
  ///
  /// In en, this message translates to:
  /// **'Your remaining share'**
  String get yourRemainingShare;

  /// No description provided for @tripGrossPkrDriverSharePkr.
  ///
  /// In en, this message translates to:
  /// **'Trip gross PKR {p0} − driver share PKR {p1}'**
  String tripGrossPkrDriverSharePkr(Object p0, Object p1);

  /// No description provided for @tripGross.
  ///
  /// In en, this message translates to:
  /// **'Trip gross'**
  String get tripGross;

  /// No description provided for @driverShare.
  ///
  /// In en, this message translates to:
  /// **'Driver share'**
  String get driverShare;

  /// No description provided for @today2.
  ///
  /// In en, this message translates to:
  /// **'Today'**
  String get today2;

  /// No description provided for @thisWeek.
  ///
  /// In en, this message translates to:
  /// **'This week'**
  String get thisWeek;

  /// No description provided for @thisMonth.
  ///
  /// In en, this message translates to:
  /// **'This month'**
  String get thisMonth;

  /// No description provided for @breakdown.
  ///
  /// In en, this message translates to:
  /// **'Breakdown'**
  String get breakdown;

  /// No description provided for @completedTrips.
  ///
  /// In en, this message translates to:
  /// **'Completed trips'**
  String get completedTrips;

  /// No description provided for @fuelCost.
  ///
  /// In en, this message translates to:
  /// **'Fuel cost'**
  String get fuelCost;

  /// No description provided for @settlementsInRange.
  ///
  /// In en, this message translates to:
  /// **'Settlements in range'**
  String get settlementsInRange;

  /// No description provided for @driverShareSource.
  ///
  /// In en, this message translates to:
  /// **'Driver share source'**
  String get driverShareSource;

  /// No description provided for @dailySplit.
  ///
  /// In en, this message translates to:
  /// **'Daily split'**
  String get dailySplit;

  /// No description provided for @pkr.
  ///
  /// In en, this message translates to:
  /// **'{p0}{p1} · PKR {p2}'**
  String pkr(Object p0, Object p1, Object p2);

  /// No description provided for @loading.
  ///
  /// In en, this message translates to:
  /// **'Loading…'**
  String get loading;

  /// No description provided for @tapToOpen.
  ///
  /// In en, this message translates to:
  /// **'Tap to open'**
  String get tapToOpen;

  /// No description provided for @paid.
  ///
  /// In en, this message translates to:
  /// **'Paid'**
  String get paid;

  /// No description provided for @last7Days.
  ///
  /// In en, this message translates to:
  /// **'Last 7 days'**
  String get last7Days;

  /// No description provided for @last30Days.
  ///
  /// In en, this message translates to:
  /// **'Last 30 days'**
  String get last30Days;

  /// No description provided for @allTime.
  ///
  /// In en, this message translates to:
  /// **'All time'**
  String get allTime;

  /// No description provided for @todayLabel.
  ///
  /// In en, this message translates to:
  /// **'Today'**
  String get todayLabel;

  /// No description provided for @pkrThisWeek.
  ///
  /// In en, this message translates to:
  /// **'PKR {p0} this week'**
  String pkrThisWeek(Object p0);

  /// No description provided for @distance.
  ///
  /// In en, this message translates to:
  /// **'Distance'**
  String get distance;

  /// No description provided for @hoursWorked.
  ///
  /// In en, this message translates to:
  /// **'Hours worked'**
  String get hoursWorked;

  /// No description provided for @allowancesRange.
  ///
  /// In en, this message translates to:
  /// **'Allowances (range)'**
  String get allowancesRange;

  /// No description provided for @evDocuments.
  ///
  /// In en, this message translates to:
  /// **'EV & documents'**
  String get evDocuments;

  /// No description provided for @noElectricVehicleAssigned.
  ///
  /// In en, this message translates to:
  /// **'No electric vehicle assigned'**
  String get noElectricVehicleAssigned;

  /// No description provided for @batteryViewAppearsWhenYourActive.
  ///
  /// In en, this message translates to:
  /// **'Battery view appears when your active vehicle is Electric.'**
  String get batteryViewAppearsWhenYourActive;

  /// No description provided for @batteryEstKm.
  ///
  /// In en, this message translates to:
  /// **'{p0}% battery · est. {p1} km'**
  String batteryEstKm(Object p0, Object p1);

  /// No description provided for @noLiveBatteryReading.
  ///
  /// In en, this message translates to:
  /// **'No live battery reading'**
  String get noLiveBatteryReading;

  /// No description provided for @rangeAlertPlanCharging.
  ///
  /// In en, this message translates to:
  /// **'Range alert — plan charging'**
  String get rangeAlertPlanCharging;

  /// No description provided for @chargingStations.
  ///
  /// In en, this message translates to:
  /// **'Charging stations'**
  String get chargingStations;

  /// No description provided for @couldNotLoadEvStatus.
  ///
  /// In en, this message translates to:
  /// **'Could not load EV status: {p0}'**
  String couldNotLoadEvStatus(Object p0);

  /// No description provided for @noExpiringDocumentsOnYourAssigned.
  ///
  /// In en, this message translates to:
  /// **'No expiring documents on your assigned vehicle.'**
  String get noExpiringDocumentsOnYourAssigned;

  /// No description provided for @documents2.
  ///
  /// In en, this message translates to:
  /// **'Documents: {p0}'**
  String documents2(Object p0);

  /// No description provided for @fatigueMonitor.
  ///
  /// In en, this message translates to:
  /// **'Fatigue monitor'**
  String get fatigueMonitor;

  /// No description provided for @couldNotLoadFatiguePrompt.
  ///
  /// In en, this message translates to:
  /// **'Could not load fatigue prompt'**
  String get couldNotLoadFatiguePrompt;

  /// No description provided for @acknowledgedStayAlert.
  ///
  /// In en, this message translates to:
  /// **'Acknowledged — stay alert'**
  String get acknowledgedStayAlert;

  /// No description provided for @fatigueAlert.
  ///
  /// In en, this message translates to:
  /// **'Fatigue alert'**
  String get fatigueAlert;

  /// No description provided for @noActiveFatiguePrompt.
  ///
  /// In en, this message translates to:
  /// **'No active fatigue prompt'**
  String get noActiveFatiguePrompt;

  /// No description provided for @respondWithinS.
  ///
  /// In en, this message translates to:
  /// **'Respond within {p0}s'**
  String respondWithinS(Object p0);

  /// No description provided for @iAmAlert.
  ///
  /// In en, this message translates to:
  /// **'I am alert'**
  String get iAmAlert;

  /// No description provided for @isAssignedToContinueAndTransfer.
  ///
  /// In en, this message translates to:
  /// **'{p0} is assigned to {p1}. Continue and transfer?'**
  String isAssignedToContinueAndTransfer(Object p0, Object p1);

  /// No description provided for @unassignDriver.
  ///
  /// In en, this message translates to:
  /// **'Unassign driver?'**
  String get unassignDriver;

  /// No description provided for @willBeRemovedFrom.
  ///
  /// In en, this message translates to:
  /// **'{p0} will be removed from {p1}.'**
  String willBeRemovedFrom(Object p0, Object p1);

  /// No description provided for @driverUnassigned.
  ///
  /// In en, this message translates to:
  /// **'Driver unassigned'**
  String get driverUnassigned;

  /// No description provided for @vehicleAssignments.
  ///
  /// In en, this message translates to:
  /// **'Vehicle assignments'**
  String get vehicleAssignments;

  /// No description provided for @assignedOpen.
  ///
  /// In en, this message translates to:
  /// **'{p0} assigned · {p1} open'**
  String assignedOpen(Object p0, Object p1);

  /// No description provided for @searchVehicleOrDriver.
  ///
  /// In en, this message translates to:
  /// **'Search vehicle or driver…'**
  String get searchVehicleOrDriver;

  /// No description provided for @noVehiclesMatch.
  ///
  /// In en, this message translates to:
  /// **'No vehicles match'**
  String get noVehiclesMatch;

  /// No description provided for @tryAnotherFilterOrSearch.
  ///
  /// In en, this message translates to:
  /// **'Try another filter or search.'**
  String get tryAnotherFilterOrSearch;

  /// No description provided for @companyFilter.
  ///
  /// In en, this message translates to:
  /// **'Company filter'**
  String get companyFilter;

  /// No description provided for @liveMap2.
  ///
  /// In en, this message translates to:
  /// **'Live map'**
  String get liveMap2;

  /// No description provided for @searchPlateNameDriver.
  ///
  /// In en, this message translates to:
  /// **'Search plate, name, driver…'**
  String get searchPlateNameDriver;

  /// No description provided for @filter.
  ///
  /// In en, this message translates to:
  /// **'Filter'**
  String get filter;

  /// No description provided for @filterByCompany.
  ///
  /// In en, this message translates to:
  /// **'Filter by company'**
  String get filterByCompany;

  /// No description provided for @defaultAllCompaniesCrossTenant.
  ///
  /// In en, this message translates to:
  /// **'Default: All Companies (cross-tenant)'**
  String get defaultAllCompaniesCrossTenant;

  /// No description provided for @allCompanies.
  ///
  /// In en, this message translates to:
  /// **'All Companies'**
  String get allCompanies;

  /// No description provided for @noCompaniesAvailable.
  ///
  /// In en, this message translates to:
  /// **'No companies available.'**
  String get noCompaniesAvailable;

  /// No description provided for @vehicles5.
  ///
  /// In en, this message translates to:
  /// **'{p0} vehicles{p1}'**
  String vehicles5(Object p0, Object p1);

  /// No description provided for @findVehicle.
  ///
  /// In en, this message translates to:
  /// **'Find vehicle'**
  String get findVehicle;

  /// No description provided for @refreshFit.
  ///
  /// In en, this message translates to:
  /// **'Refresh & fit'**
  String get refreshFit;

  /// No description provided for @noVehiclesWithGpsPositions0.
  ///
  /// In en, this message translates to:
  /// **'No vehicles with GPS positions (0 vehicles)'**
  String get noVehiclesWithGpsPositions0;

  /// No description provided for @zoomIn.
  ///
  /// In en, this message translates to:
  /// **'Zoom in'**
  String get zoomIn;

  /// No description provided for @zoomOut.
  ///
  /// In en, this message translates to:
  /// **'Zoom out'**
  String get zoomOut;

  /// No description provided for @mapType.
  ///
  /// In en, this message translates to:
  /// **'Map type'**
  String get mapType;

  /// No description provided for @searchVehicle.
  ///
  /// In en, this message translates to:
  /// **'Search vehicle'**
  String get searchVehicle;

  /// No description provided for @previousTrip.
  ///
  /// In en, this message translates to:
  /// **'Previous trip'**
  String get previousTrip;

  /// No description provided for @stepBack.
  ///
  /// In en, this message translates to:
  /// **'Step back'**
  String get stepBack;

  /// No description provided for @previousEvent.
  ///
  /// In en, this message translates to:
  /// **'Previous event'**
  String get previousEvent;

  /// No description provided for @nextEvent.
  ///
  /// In en, this message translates to:
  /// **'Next event'**
  String get nextEvent;

  /// No description provided for @stepForward.
  ///
  /// In en, this message translates to:
  /// **'Step forward'**
  String get stepForward;

  /// No description provided for @nextTrip.
  ///
  /// In en, this message translates to:
  /// **'Next trip'**
  String get nextTrip;

  /// No description provided for @playbackSpeedX.
  ///
  /// In en, this message translates to:
  /// **'Playback speed {p0}x'**
  String playbackSpeedX(Object p0);

  /// No description provided for @playbackSpeed.
  ///
  /// In en, this message translates to:
  /// **'Playback speed'**
  String get playbackSpeed;

  /// No description provided for @filter2.
  ///
  /// In en, this message translates to:
  /// **'Filter {p0}'**
  String filter2(Object p0);

  /// No description provided for @noEventsInThisTrip.
  ///
  /// In en, this message translates to:
  /// **'No events in this trip'**
  String get noEventsInThisTrip;

  /// No description provided for @legend.
  ///
  /// In en, this message translates to:
  /// **'Legend'**
  String get legend;

  /// No description provided for @travelled.
  ///
  /// In en, this message translates to:
  /// **'Travelled'**
  String get travelled;

  /// No description provided for @stopVisited.
  ///
  /// In en, this message translates to:
  /// **'Stop visited'**
  String get stopVisited;

  /// No description provided for @stopUpcoming.
  ///
  /// In en, this message translates to:
  /// **'Stop upcoming'**
  String get stopUpcoming;

  /// No description provided for @route.
  ///
  /// In en, this message translates to:
  /// **'Route'**
  String get route;

  /// No description provided for @recenterVehicle.
  ///
  /// In en, this message translates to:
  /// **'Recenter vehicle'**
  String get recenterVehicle;

  /// No description provided for @fitRoute.
  ///
  /// In en, this message translates to:
  /// **'Fit route'**
  String get fitRoute;

  /// No description provided for @mapLayers.
  ///
  /// In en, this message translates to:
  /// **'Map layers'**
  String get mapLayers;

  /// No description provided for @standard.
  ///
  /// In en, this message translates to:
  /// **'Standard'**
  String get standard;

  /// No description provided for @satellite.
  ///
  /// In en, this message translates to:
  /// **'Satellite'**
  String get satellite;

  /// No description provided for @needAtLeast2GpsPoints.
  ///
  /// In en, this message translates to:
  /// **'Need at least 2 GPS points to play'**
  String get needAtLeast2GpsPoints;

  /// No description provided for @mapIsStillLoadingTryAgain.
  ///
  /// In en, this message translates to:
  /// **'Map is still loading. Try again in a moment.'**
  String get mapIsStillLoadingTryAgain;

  /// No description provided for @noGpsPositionAvailableToCenter.
  ///
  /// In en, this message translates to:
  /// **'No GPS position available to center on.'**
  String get noGpsPositionAvailableToCenter;

  /// No description provided for @maxRangeIs7Days.
  ///
  /// In en, this message translates to:
  /// **'Max range is 7 days.'**
  String get maxRangeIs7Days;

  /// No description provided for @coordinatesCopied.
  ///
  /// In en, this message translates to:
  /// **'Coordinates copied'**
  String get coordinatesCopied;

  /// No description provided for @noStopsInThisRange.
  ///
  /// In en, this message translates to:
  /// **'No stops in this range'**
  String get noStopsInThisRange;

  /// No description provided for @stopsParking.
  ///
  /// In en, this message translates to:
  /// **'Stops & parking ({p0})'**
  String stopsParking(Object p0);

  /// No description provided for @tripAnalytics.
  ///
  /// In en, this message translates to:
  /// **'Trip analytics'**
  String get tripAnalytics;

  /// No description provided for @stopsParking2.
  ///
  /// In en, this message translates to:
  /// **'{p0} stops & parking'**
  String stopsParking2(Object p0);

  /// No description provided for @openListForAddressTimeAnd.
  ///
  /// In en, this message translates to:
  /// **'Open list for address, time, and duration'**
  String get openListForAddressTimeAnd;

  /// No description provided for @explainThisTrip.
  ///
  /// In en, this message translates to:
  /// **'Explain this trip'**
  String get explainThisTrip;

  /// No description provided for @close.
  ///
  /// In en, this message translates to:
  /// **'Close'**
  String get close;

  /// No description provided for @tripSummary.
  ///
  /// In en, this message translates to:
  /// **'Trip summary'**
  String get tripSummary;

  /// No description provided for @resolvingExactLocation.
  ///
  /// In en, this message translates to:
  /// **'Resolving exact location…'**
  String get resolvingExactLocation;

  /// No description provided for @viewOnGoogleMaps.
  ///
  /// In en, this message translates to:
  /// **'View on Google Maps'**
  String get viewOnGoogleMaps;

  /// No description provided for @moreActions.
  ///
  /// In en, this message translates to:
  /// **'More actions'**
  String get moreActions;

  /// No description provided for @tripStatistics.
  ///
  /// In en, this message translates to:
  /// **'Trip statistics'**
  String get tripStatistics;

  /// No description provided for @stopsParking3.
  ///
  /// In en, this message translates to:
  /// **'Stops & parking'**
  String get stopsParking3;

  /// No description provided for @backToTripList.
  ///
  /// In en, this message translates to:
  /// **'Back to trip list'**
  String get backToTripList;

  /// No description provided for @playFullRange.
  ///
  /// In en, this message translates to:
  /// **'Play full range'**
  String get playFullRange;

  /// No description provided for @shareSummary.
  ///
  /// In en, this message translates to:
  /// **'Share summary'**
  String get shareSummary;

  /// No description provided for @shareTripReport.
  ///
  /// In en, this message translates to:
  /// **'Share trip report'**
  String get shareTripReport;

  /// No description provided for @exportGpx.
  ///
  /// In en, this message translates to:
  /// **'Export GPX'**
  String get exportGpx;

  /// No description provided for @exportKml.
  ///
  /// In en, this message translates to:
  /// **'Export KML'**
  String get exportKml;

  /// No description provided for @exportCsv.
  ///
  /// In en, this message translates to:
  /// **'Export CSV'**
  String get exportCsv;

  /// No description provided for @copyCoordinates.
  ///
  /// In en, this message translates to:
  /// **'Copy coordinates'**
  String get copyCoordinates;

  /// No description provided for @xKm.
  ///
  /// In en, this message translates to:
  /// **'{p0}x · {p1} km'**
  String xKm(Object p0, Object p1);

  /// No description provided for @eventFilters.
  ///
  /// In en, this message translates to:
  /// **'Event filters'**
  String get eventFilters;

  /// No description provided for @eventTimeline.
  ///
  /// In en, this message translates to:
  /// **'Event timeline'**
  String get eventTimeline;

  /// No description provided for @stops.
  ///
  /// In en, this message translates to:
  /// **'{p0} stops'**
  String stops(Object p0);

  /// No description provided for @motion.
  ///
  /// In en, this message translates to:
  /// **'Motion'**
  String get motion;

  /// No description provided for @stops2.
  ///
  /// In en, this message translates to:
  /// **'Stops'**
  String get stops2;

  /// No description provided for @all.
  ///
  /// In en, this message translates to:
  /// **'All'**
  String get all;

  /// No description provided for @loadingTrips.
  ///
  /// In en, this message translates to:
  /// **'Loading trips...'**
  String get loadingTrips;

  /// No description provided for @showAllTrips.
  ///
  /// In en, this message translates to:
  /// **'Show all trips'**
  String get showAllTrips;

  /// No description provided for @tripHistory.
  ///
  /// In en, this message translates to:
  /// **'Trip history'**
  String get tripHistory;

  /// No description provided for @gpsAccessRequired.
  ///
  /// In en, this message translates to:
  /// **'GPS access required'**
  String get gpsAccessRequired;

  /// No description provided for @youDoNotHavePermissionTo.
  ///
  /// In en, this message translates to:
  /// **'You do not have permission to view trip history or playback. Ask an admin for GPS.View.'**
  String get youDoNotHavePermissionTo;

  /// No description provided for @accessDenied.
  ///
  /// In en, this message translates to:
  /// **'Access denied'**
  String get accessDenied;

  /// No description provided for @loadingTrip.
  ///
  /// In en, this message translates to:
  /// **'Loading trip...'**
  String get loadingTrip;

  /// No description provided for @noGpsPointsForThisTrip.
  ///
  /// In en, this message translates to:
  /// **'No GPS points for this trip.'**
  String get noGpsPointsForThisTrip;

  /// No description provided for @backToTrips.
  ///
  /// In en, this message translates to:
  /// **'Back to trips'**
  String get backToTrips;

  /// No description provided for @yesterday.
  ///
  /// In en, this message translates to:
  /// **'Yesterday'**
  String get yesterday;

  /// No description provided for @last24Hours.
  ///
  /// In en, this message translates to:
  /// **'Last 24 hours'**
  String get last24Hours;

  /// No description provided for @last3Days.
  ///
  /// In en, this message translates to:
  /// **'Last 3 days'**
  String get last3Days;

  /// No description provided for @last6Hours.
  ///
  /// In en, this message translates to:
  /// **'Last 6 hours'**
  String get last6Hours;

  /// No description provided for @customRange.
  ///
  /// In en, this message translates to:
  /// **'Custom range'**
  String get customRange;

  /// No description provided for @duration.
  ///
  /// In en, this message translates to:
  /// **'Duration'**
  String get duration;

  /// No description provided for @avg.
  ///
  /// In en, this message translates to:
  /// **'Avg'**
  String get avg;

  /// No description provided for @max.
  ///
  /// In en, this message translates to:
  /// **'Max'**
  String get max;

  /// No description provided for @filterVehicles.
  ///
  /// In en, this message translates to:
  /// **'Filter Vehicles'**
  String get filterVehicles;

  /// No description provided for @ignition.
  ///
  /// In en, this message translates to:
  /// **'Ignition'**
  String get ignition;

  /// No description provided for @gpsSignal.
  ///
  /// In en, this message translates to:
  /// **'GPS Signal'**
  String get gpsSignal;

  /// No description provided for @clearAll.
  ///
  /// In en, this message translates to:
  /// **'Clear all'**
  String get clearAll;

  /// No description provided for @apply.
  ///
  /// In en, this message translates to:
  /// **'Apply'**
  String get apply;

  /// No description provided for @driver2.
  ///
  /// In en, this message translates to:
  /// **'Driver: {p0}'**
  String driver2(Object p0);

  /// No description provided for @lastSeen.
  ///
  /// In en, this message translates to:
  /// **'Last seen: {p0}'**
  String lastSeen(Object p0);

  /// No description provided for @notReportingRecently.
  ///
  /// In en, this message translates to:
  /// **'⚠ Not reporting recently'**
  String get notReportingRecently;

  /// No description provided for @view.
  ///
  /// In en, this message translates to:
  /// **'View →'**
  String get view;

  /// No description provided for @callDriver.
  ///
  /// In en, this message translates to:
  /// **'Call driver'**
  String get callDriver;

  /// No description provided for @whatsappDriver.
  ///
  /// In en, this message translates to:
  /// **'WhatsApp driver'**
  String get whatsappDriver;

  /// No description provided for @emergencyContact.
  ///
  /// In en, this message translates to:
  /// **'Emergency contact'**
  String get emergencyContact;

  /// No description provided for @call.
  ///
  /// In en, this message translates to:
  /// **'Call'**
  String get call;

  /// No description provided for @whatsapp.
  ///
  /// In en, this message translates to:
  /// **'WhatsApp'**
  String get whatsapp;

  /// No description provided for @emergency.
  ///
  /// In en, this message translates to:
  /// **'Emergency'**
  String get emergency;

  /// No description provided for @noLiveGpsPositionYet.
  ///
  /// In en, this message translates to:
  /// **'No live GPS position yet'**
  String get noLiveGpsPositionYet;

  /// No description provided for @retryTrackerDetails.
  ///
  /// In en, this message translates to:
  /// **'Retry tracker details'**
  String get retryTrackerDetails;

  /// No description provided for @trackerDetailsFailedToLoad.
  ///
  /// In en, this message translates to:
  /// **'Tracker details failed to load.'**
  String get trackerDetailsFailedToLoad;

  /// No description provided for @centerVehicle.
  ///
  /// In en, this message translates to:
  /// **'Center vehicle'**
  String get centerVehicle;

  /// No description provided for @fullScreen.
  ///
  /// In en, this message translates to:
  /// **'Full screen'**
  String get fullScreen;

  /// No description provided for @engineGpsCommands.
  ///
  /// In en, this message translates to:
  /// **'Engine / GPS commands'**
  String get engineGpsCommands;

  /// No description provided for @exitFullScreen.
  ///
  /// In en, this message translates to:
  /// **'Exit full screen'**
  String get exitFullScreen;

  /// No description provided for @kmH.
  ///
  /// In en, this message translates to:
  /// **'{p0} · {p1} km/h'**
  String kmH(Object p0, Object p1);

  /// No description provided for @youDoNotHavePermissionTo2.
  ///
  /// In en, this message translates to:
  /// **'You do not have permission to view playback history. Ask an admin for GPS.View.'**
  String get youDoNotHavePermissionTo2;

  /// No description provided for @playbackHistory.
  ///
  /// In en, this message translates to:
  /// **'Playback History'**
  String get playbackHistory;

  /// No description provided for @selectPeriodReviewTripsThenOpen.
  ///
  /// In en, this message translates to:
  /// **'Select a period, review trips, then open the map player.'**
  String get selectPeriodReviewTripsThenOpen;

  /// No description provided for @selectPeriod.
  ///
  /// In en, this message translates to:
  /// **'Select a period'**
  String get selectPeriod;

  /// No description provided for @recentTrips.
  ///
  /// In en, this message translates to:
  /// **'Recent Trips'**
  String get recentTrips;

  /// No description provided for @viewPlayback.
  ///
  /// In en, this message translates to:
  /// **'View Playback'**
  String get viewPlayback;

  /// No description provided for @customDateTime.
  ///
  /// In en, this message translates to:
  /// **'Custom date & time'**
  String get customDateTime;

  /// No description provided for @available2.
  ///
  /// In en, this message translates to:
  /// **'{p0} {p1} available'**
  String available2(Object p0, Object p1);

  /// No description provided for @kmTravelledDriving.
  ///
  /// In en, this message translates to:
  /// **'{p0} km travelled · {p1} driving'**
  String kmTravelledDriving(Object p0, Object p1);

  /// No description provided for @lastActivity.
  ///
  /// In en, this message translates to:
  /// **'Last activity'**
  String get lastActivity;

  /// No description provided for @km.
  ///
  /// In en, this message translates to:
  /// **'{p0} km · {p1}'**
  String km(Object p0, Object p1);

  /// No description provided for @kmAvg.
  ///
  /// In en, this message translates to:
  /// **'{p0} km · {p1} · Avg {p2}'**
  String kmAvg(Object p0, Object p1, Object p2);

  /// No description provided for @noGpsHistory.
  ///
  /// In en, this message translates to:
  /// **'No GPS history'**
  String get noGpsHistory;

  /// No description provided for @noGpsPositionsWereRecordedFor.
  ///
  /// In en, this message translates to:
  /// **'No GPS positions were recorded for this vehicle during the selected period.'**
  String get noGpsPositionsWereRecordedFor;

  /// No description provided for @changeDateRange.
  ///
  /// In en, this message translates to:
  /// **'Change date range'**
  String get changeDateRange;

  /// No description provided for @couldNotLoadPlaybackHistory.
  ///
  /// In en, this message translates to:
  /// **'Could not load playback history'**
  String get couldNotLoadPlaybackHistory;

  /// No description provided for @takePhoto.
  ///
  /// In en, this message translates to:
  /// **'Take Photo'**
  String get takePhoto;

  /// No description provided for @chooseFromGallery.
  ///
  /// In en, this message translates to:
  /// **'Choose from Gallery'**
  String get chooseFromGallery;

  /// No description provided for @removePhoto.
  ///
  /// In en, this message translates to:
  /// **'Remove photo'**
  String get removePhoto;

  /// No description provided for @addReceiptPhotoFirst.
  ///
  /// In en, this message translates to:
  /// **'Add a receipt photo first'**
  String get addReceiptPhotoFirst;

  /// No description provided for @couldNotReadAmountsEnterDetails.
  ///
  /// In en, this message translates to:
  /// **'Could not read amounts — enter details manually'**
  String get couldNotReadAmountsEnterDetails;

  /// No description provided for @ocrFilledFieldsConfidenceReviewBefore.
  ///
  /// In en, this message translates to:
  /// **'OCR filled fields ({p0}% confidence) — review before submit'**
  String ocrFilledFieldsConfidenceReviewBefore(Object p0);

  /// No description provided for @selectVehicle.
  ///
  /// In en, this message translates to:
  /// **'Select a vehicle'**
  String get selectVehicle;

  /// No description provided for @enterLitersOrderedAtPump.
  ///
  /// In en, this message translates to:
  /// **'Enter liters ordered at the pump'**
  String get enterLitersOrderedAtPump;

  /// No description provided for @receiptPhotoIsRequired.
  ///
  /// In en, this message translates to:
  /// **'Receipt photo is required'**
  String get receiptPhotoIsRequired;

  /// No description provided for @checkOdometer.
  ///
  /// In en, this message translates to:
  /// **'Check the odometer'**
  String get checkOdometer;

  /// No description provided for @saveAnyway.
  ///
  /// In en, this message translates to:
  /// **'{p0}\n\nSave anyway?'**
  String saveAnyway(Object p0);

  /// No description provided for @edit.
  ///
  /// In en, this message translates to:
  /// **'Edit'**
  String get edit;

  /// No description provided for @saveAnyway2.
  ///
  /// In en, this message translates to:
  /// **'Save anyway'**
  String get saveAnyway2;

  /// No description provided for @noVehiclesAvailableAssignVehicleTo.
  ///
  /// In en, this message translates to:
  /// **'No vehicles available. Assign a vehicle to a trip first.'**
  String get noVehiclesAvailableAssignVehicleTo;

  /// No description provided for @logLitersAtPump.
  ///
  /// In en, this message translates to:
  /// **'Log liters at pump'**
  String get logLitersAtPump;

  /// No description provided for @afterYouLeaveStationObdFuel.
  ///
  /// In en, this message translates to:
  /// **'After you leave the station, OBD fuel level is checked against this order.'**
  String get afterYouLeaveStationObdFuel;

  /// No description provided for @litersOrdered.
  ///
  /// In en, this message translates to:
  /// **'Liters ordered'**
  String get litersOrdered;

  /// No description provided for @stationOptional.
  ///
  /// In en, this message translates to:
  /// **'Station (optional)'**
  String get stationOptional;

  /// No description provided for @fullReceipt.
  ///
  /// In en, this message translates to:
  /// **'Full receipt'**
  String get fullReceipt;

  /// No description provided for @fuelType.
  ///
  /// In en, this message translates to:
  /// **'Fuel Type'**
  String get fuelType;

  /// No description provided for @liters.
  ///
  /// In en, this message translates to:
  /// **'Liters'**
  String get liters;

  /// No description provided for @priceLiter.
  ///
  /// In en, this message translates to:
  /// **'Price / Liter'**
  String get priceLiter;

  /// No description provided for @totalCost.
  ///
  /// In en, this message translates to:
  /// **'Total Cost'**
  String get totalCost;

  /// No description provided for @odometerReading.
  ///
  /// In en, this message translates to:
  /// **'Odometer Reading'**
  String get odometerReading;

  /// No description provided for @stationName.
  ///
  /// In en, this message translates to:
  /// **'Station Name'**
  String get stationName;

  /// No description provided for @eGPsoShellMain.
  ///
  /// In en, this message translates to:
  /// **'e.g. PSO Shell Main'**
  String get eGPsoShellMain;

  /// No description provided for @uploadReceipt.
  ///
  /// In en, this message translates to:
  /// **'Upload Receipt'**
  String get uploadReceipt;

  /// No description provided for @recentReceipts.
  ///
  /// In en, this message translates to:
  /// **'Recent receipts'**
  String get recentReceipts;

  /// No description provided for @noFuelReceiptsYet.
  ///
  /// In en, this message translates to:
  /// **'No fuel receipts yet.'**
  String get noFuelReceiptsYet;

  /// No description provided for @tapToPreviewCompressed.
  ///
  /// In en, this message translates to:
  /// **'Tap to preview · compressed'**
  String get tapToPreviewCompressed;

  /// No description provided for @addReceiptPhotoRequired.
  ///
  /// In en, this message translates to:
  /// **'Add receipt photo (required)'**
  String get addReceiptPhotoRequired;

  /// No description provided for @cameraOrGalleryAutoCompressed.
  ///
  /// In en, this message translates to:
  /// **'Camera or gallery · auto-compressed'**
  String get cameraOrGalleryAutoCompressed;

  /// No description provided for @receiptPreview.
  ///
  /// In en, this message translates to:
  /// **'Receipt preview'**
  String get receiptPreview;

  /// No description provided for @receipt.
  ///
  /// In en, this message translates to:
  /// **'Receipt'**
  String get receipt;

  /// No description provided for @backgroundLocation.
  ///
  /// In en, this message translates to:
  /// **'Background location'**
  String get backgroundLocation;

  /// No description provided for @sheikhgoTrackingCollectsYourPreciseLocation.
  ///
  /// In en, this message translates to:
  /// **'SheikhGo Tracking collects your precise location while a trip is active, including when the app is in the background or the screen is off.\n\nThis is used only for live trip and fleet GPS tracking so dispatch can see your vehicle location. Location sharing stops when you end tracking.\n\nOn the next screen, choose “Allow all the time” (or Always) so tracking can continue reliably.'**
  String get sheikhgoTrackingCollectsYourPreciseLocation;

  /// No description provided for @notNow.
  ///
  /// In en, this message translates to:
  /// **'Not now'**
  String get notNow;

  /// No description provided for @deviceHealth.
  ///
  /// In en, this message translates to:
  /// **'Device health'**
  String get deviceHealth;

  /// No description provided for @commands.
  ///
  /// In en, this message translates to:
  /// **'Commands'**
  String get commands;

  /// No description provided for @deviceCommands.
  ///
  /// In en, this message translates to:
  /// **'Device commands'**
  String get deviceCommands;

  /// No description provided for @editZone.
  ///
  /// In en, this message translates to:
  /// **'Edit zone'**
  String get editZone;

  /// No description provided for @sincePosition.
  ///
  /// In en, this message translates to:
  /// **'{p0} since {p1} · position {p2}'**
  String sincePosition(Object p0, Object p1, Object p2);

  /// No description provided for @deleteZone.
  ///
  /// In en, this message translates to:
  /// **'Delete zone?'**
  String get deleteZone;

  /// No description provided for @andItsAssignmentsAndAlertRules.
  ///
  /// In en, this message translates to:
  /// **'\"{p0}\" and its assignments and alert rules will be removed. Past alerts are kept.'**
  String andItsAssignmentsAndAlertRules(Object p0);

  /// No description provided for @delete.
  ///
  /// In en, this message translates to:
  /// **'Delete'**
  String get delete;

  /// No description provided for @deleteZone2.
  ///
  /// In en, this message translates to:
  /// **'Delete zone'**
  String get deleteZone2;

  /// No description provided for @circle.
  ///
  /// In en, this message translates to:
  /// **'Circle'**
  String get circle;

  /// No description provided for @polygon.
  ///
  /// In en, this message translates to:
  /// **'Polygon'**
  String get polygon;

  /// No description provided for @rect.
  ///
  /// In en, this message translates to:
  /// **'Rect'**
  String get rect;

  /// No description provided for @radiusM.
  ///
  /// In en, this message translates to:
  /// **'Radius: {p0} m'**
  String radiusM(Object p0);

  /// No description provided for @undoPoint.
  ///
  /// In en, this message translates to:
  /// **'Undo point'**
  String get undoPoint;

  /// No description provided for @clearShape.
  ///
  /// In en, this message translates to:
  /// **'Clear shape'**
  String get clearShape;

  /// No description provided for @zoneName.
  ///
  /// In en, this message translates to:
  /// **'Zone name'**
  String get zoneName;

  /// No description provided for @category.
  ///
  /// In en, this message translates to:
  /// **'Category'**
  String get category;

  /// No description provided for @vehiclesToWatch.
  ///
  /// In en, this message translates to:
  /// **'Vehicles to watch'**
  String get vehiclesToWatch;

  /// No description provided for @alertOnEnter.
  ///
  /// In en, this message translates to:
  /// **'Alert on enter'**
  String get alertOnEnter;

  /// No description provided for @alertOnExit.
  ///
  /// In en, this message translates to:
  /// **'Alert on exit'**
  String get alertOnExit;

  /// No description provided for @inactiveZonesAreNotMonitored.
  ///
  /// In en, this message translates to:
  /// **'Inactive zones are not monitored.'**
  String get inactiveZonesAreNotMonitored;

  /// No description provided for @descriptionOptional.
  ///
  /// In en, this message translates to:
  /// **'Description (optional)'**
  String get descriptionOptional;

  /// No description provided for @vehicles6.
  ///
  /// In en, this message translates to:
  /// **'Vehicles ({p0})'**
  String vehicles6(Object p0);

  /// No description provided for @done.
  ///
  /// In en, this message translates to:
  /// **'Done'**
  String get done;

  /// No description provided for @searchVehicles.
  ///
  /// In en, this message translates to:
  /// **'Search vehicles'**
  String get searchVehicles;

  /// No description provided for @noVehiclesFound.
  ///
  /// In en, this message translates to:
  /// **'No vehicles found.'**
  String get noVehiclesFound;

  /// No description provided for @newZone.
  ///
  /// In en, this message translates to:
  /// **'New zone'**
  String get newZone;

  /// No description provided for @geofencingAddOnNotEnabled.
  ///
  /// In en, this message translates to:
  /// **'Geofencing add-on not enabled'**
  String get geofencingAddOnNotEnabled;

  /// No description provided for @checkAgain.
  ///
  /// In en, this message translates to:
  /// **'Check again'**
  String get checkAgain;

  /// No description provided for @searchZones.
  ///
  /// In en, this message translates to:
  /// **'Search zones'**
  String get searchZones;

  /// No description provided for @noGeofencesMatch.
  ///
  /// In en, this message translates to:
  /// **'No geofences match'**
  String get noGeofencesMatch;

  /// No description provided for @noGeofencesMatchCurrentFilters.
  ///
  /// In en, this message translates to:
  /// **'No geofences match the current filters.'**
  String get noGeofencesMatchCurrentFilters;

  /// No description provided for @gpsCommands2.
  ///
  /// In en, this message translates to:
  /// **'GPS Commands'**
  String get gpsCommands2;

  /// No description provided for @deviceCommandsAreRestrictedToSuper.
  ///
  /// In en, this message translates to:
  /// **'Device commands are restricted to Super Admin.'**
  String get deviceCommandsAreRestrictedToSuper;

  /// No description provided for @selectVehicleToManageGpsCommands.
  ///
  /// In en, this message translates to:
  /// **'Select a vehicle to manage GPS commands remotely.'**
  String get selectVehicleToManageGpsCommands;

  /// No description provided for @noVehiclesWithGps.
  ///
  /// In en, this message translates to:
  /// **'No vehicles with GPS'**
  String get noVehiclesWithGps;

  /// No description provided for @fuelDashboard.
  ///
  /// In en, this message translates to:
  /// **'Fuel dashboard'**
  String get fuelDashboard;

  /// No description provided for @openVehicleFuelTabForPer.
  ///
  /// In en, this message translates to:
  /// **'Open a vehicle → Fuel tab for per-vehicle history. Theft and refill detection follow GPS analytics when telemetry is available.'**
  String get openVehicleFuelTabForPer;

  /// No description provided for @mileageDashboard.
  ///
  /// In en, this message translates to:
  /// **'Mileage dashboard'**
  String get mileageDashboard;

  /// No description provided for @km2.
  ///
  /// In en, this message translates to:
  /// **'{p0} km'**
  String km2(Object p0);

  /// No description provided for @avgDailyKm.
  ///
  /// In en, this message translates to:
  /// **'Avg daily: {p0} km'**
  String avgDailyKm(Object p0);

  /// No description provided for @drivingMin.
  ///
  /// In en, this message translates to:
  /// **'Driving: {p0} min'**
  String drivingMin(Object p0);

  /// No description provided for @openVehicleHistoryPlaybackForRoute.
  ///
  /// In en, this message translates to:
  /// **'Open vehicle history playback for route-level mileage and trip trends.'**
  String get openVehicleHistoryPlaybackForRoute;

  /// No description provided for @noGpsTripsInThisRange.
  ///
  /// In en, this message translates to:
  /// **'No GPS trips in this range'**
  String get noGpsTripsInThisRange;

  /// No description provided for @selectAnotherDateRangeOrPull.
  ///
  /// In en, this message translates to:
  /// **'Select another date range or pull to refresh.'**
  String get selectAnotherDateRangeOrPull;

  /// No description provided for @min.
  ///
  /// In en, this message translates to:
  /// **'{p0} min'**
  String min(Object p0);

  /// No description provided for @maxKmH.
  ///
  /// In en, this message translates to:
  /// **'max {p0} km/h'**
  String maxKmH(Object p0);

  /// No description provided for @jumpToLiveAlertQueuesFiltered.
  ///
  /// In en, this message translates to:
  /// **'Jump to live alert queues filtered by incident type.'**
  String get jumpToLiveAlertQueuesFiltered;

  /// No description provided for @scopedFleetQueriesRunOnServer.
  ///
  /// In en, this message translates to:
  /// **'Scoped fleet queries run on the server. Open Copilot for free-form chat.'**
  String get scopedFleetQueriesRunOnServer;

  /// No description provided for @openAiCopilot.
  ///
  /// In en, this message translates to:
  /// **'Open AI Copilot'**
  String get openAiCopilot;

  /// No description provided for @vehicleInspection.
  ///
  /// In en, this message translates to:
  /// **'Vehicle Inspection'**
  String get vehicleInspection;

  /// No description provided for @complete.
  ///
  /// In en, this message translates to:
  /// **'Complete: {p0}'**
  String complete(Object p0);

  /// No description provided for @odometerReading2.
  ///
  /// In en, this message translates to:
  /// **'Odometer reading'**
  String get odometerReading2;

  /// No description provided for @checklist.
  ///
  /// In en, this message translates to:
  /// **'Checklist'**
  String get checklist;

  /// No description provided for @pass.
  ///
  /// In en, this message translates to:
  /// **'Pass'**
  String get pass;

  /// No description provided for @warn.
  ///
  /// In en, this message translates to:
  /// **'Warn'**
  String get warn;

  /// No description provided for @fail.
  ///
  /// In en, this message translates to:
  /// **'Fail'**
  String get fail;

  /// No description provided for @photos.
  ///
  /// In en, this message translates to:
  /// **'Photos'**
  String get photos;

  /// No description provided for @signature.
  ///
  /// In en, this message translates to:
  /// **'Signature'**
  String get signature;

  /// No description provided for @clearSignature.
  ///
  /// In en, this message translates to:
  /// **'Clear signature'**
  String get clearSignature;

  /// No description provided for @comments.
  ///
  /// In en, this message translates to:
  /// **'Comments'**
  String get comments;

  /// No description provided for @submitInspection.
  ///
  /// In en, this message translates to:
  /// **'Submit Inspection'**
  String get submitInspection;

  /// No description provided for @noInspectionsYet.
  ///
  /// In en, this message translates to:
  /// **'No inspections yet'**
  String get noInspectionsYet;

  /// No description provided for @rejectionReason.
  ///
  /// In en, this message translates to:
  /// **'Rejection reason'**
  String get rejectionReason;

  /// No description provided for @serviceRequest.
  ///
  /// In en, this message translates to:
  /// **'Service request'**
  String get serviceRequest;

  /// No description provided for @openVehicle.
  ///
  /// In en, this message translates to:
  /// **'Open vehicle'**
  String get openVehicle;

  /// No description provided for @openWorkOrder.
  ///
  /// In en, this message translates to:
  /// **'Open work order'**
  String get openWorkOrder;

  /// No description provided for @approve.
  ///
  /// In en, this message translates to:
  /// **'Approve'**
  String get approve;

  /// No description provided for @reject.
  ///
  /// In en, this message translates to:
  /// **'Reject'**
  String get reject;

  /// No description provided for @convertToWorkOrder.
  ///
  /// In en, this message translates to:
  /// **'Convert to work order'**
  String get convertToWorkOrder;

  /// No description provided for @workOrder.
  ///
  /// In en, this message translates to:
  /// **'Work order'**
  String get workOrder;

  /// No description provided for @partsUsed.
  ///
  /// In en, this message translates to:
  /// **'Parts used'**
  String get partsUsed;

  /// No description provided for @openServiceRequest.
  ///
  /// In en, this message translates to:
  /// **'Open service request'**
  String get openServiceRequest;

  /// No description provided for @startWork.
  ///
  /// In en, this message translates to:
  /// **'Start work'**
  String get startWork;

  /// No description provided for @markCompleted.
  ///
  /// In en, this message translates to:
  /// **'Mark completed'**
  String get markCompleted;

  /// No description provided for @missingMaintenanceRequestCreate.
  ///
  /// In en, this message translates to:
  /// **'Missing Maintenance.Request.Create'**
  String get missingMaintenanceRequestCreate;

  /// No description provided for @serviceRequestCreated.
  ///
  /// In en, this message translates to:
  /// **'Service request created'**
  String get serviceRequestCreated;

  /// No description provided for @missingMaintenanceWorkorderManage.
  ///
  /// In en, this message translates to:
  /// **'Missing Maintenance.WorkOrder.Manage'**
  String get missingMaintenanceWorkorderManage;

  /// No description provided for @workOrderCreated.
  ///
  /// In en, this message translates to:
  /// **'Work order created'**
  String get workOrderCreated;

  /// No description provided for @descriptionNeedsAtLeast10Characters.
  ///
  /// In en, this message translates to:
  /// **'Description needs at least 10 characters'**
  String get descriptionNeedsAtLeast10Characters;

  /// No description provided for @newServiceRequest.
  ///
  /// In en, this message translates to:
  /// **'New service request'**
  String get newServiceRequest;

  /// No description provided for @requestType.
  ///
  /// In en, this message translates to:
  /// **'Request type'**
  String get requestType;

  /// No description provided for @priority.
  ///
  /// In en, this message translates to:
  /// **'Priority'**
  String get priority;

  /// No description provided for @description.
  ///
  /// In en, this message translates to:
  /// **'Description'**
  String get description;

  /// No description provided for @breakdownLocationOptional.
  ///
  /// In en, this message translates to:
  /// **'Breakdown location (optional)'**
  String get breakdownLocationOptional;

  /// No description provided for @createRequest.
  ///
  /// In en, this message translates to:
  /// **'Create request'**
  String get createRequest;

  /// No description provided for @newWorkOrder.
  ///
  /// In en, this message translates to:
  /// **'New work order'**
  String get newWorkOrder;

  /// No description provided for @maintenanceType.
  ///
  /// In en, this message translates to:
  /// **'Maintenance type'**
  String get maintenanceType;

  /// No description provided for @serviceType.
  ///
  /// In en, this message translates to:
  /// **'Service type'**
  String get serviceType;

  /// No description provided for @notesOptional.
  ///
  /// In en, this message translates to:
  /// **'Notes (optional)'**
  String get notesOptional;

  /// No description provided for @createWorkOrder.
  ///
  /// In en, this message translates to:
  /// **'Create work order'**
  String get createWorkOrder;

  /// No description provided for @request.
  ///
  /// In en, this message translates to:
  /// **'Request'**
  String get request;

  /// No description provided for @monthCost.
  ///
  /// In en, this message translates to:
  /// **'Month cost'**
  String get monthCost;

  /// No description provided for @requestsOpenPendingApproved.
  ///
  /// In en, this message translates to:
  /// **'Requests · Open {p0} · Pending {p1} · Approved {p2}'**
  String requestsOpenPendingApproved(Object p0, Object p1, Object p2);

  /// No description provided for @workOrdersOpenInProgressDone.
  ///
  /// In en, this message translates to:
  /// **'Work orders · Open {p0} · In progress {p1} · Done {p2}'**
  String workOrdersOpenInProgressDone(Object p0, Object p1, Object p2);

  /// No description provided for @predictiveAlerts.
  ///
  /// In en, this message translates to:
  /// **'Predictive alerts'**
  String get predictiveAlerts;

  /// No description provided for @upcomingServices.
  ///
  /// In en, this message translates to:
  /// **'Upcoming services'**
  String get upcomingServices;

  /// No description provided for @recentWorkOrders.
  ///
  /// In en, this message translates to:
  /// **'Recent work orders'**
  String get recentWorkOrders;

  /// No description provided for @searchRequests.
  ///
  /// In en, this message translates to:
  /// **'Search requests…'**
  String get searchRequests;

  /// No description provided for @noRequests.
  ///
  /// In en, this message translates to:
  /// **'No requests'**
  String get noRequests;

  /// No description provided for @loadMore.
  ///
  /// In en, this message translates to:
  /// **'Load more ({p0}/{p1})'**
  String loadMore(Object p0, Object p1);

  /// No description provided for @searchWorkOrders.
  ///
  /// In en, this message translates to:
  /// **'Search work orders…'**
  String get searchWorkOrders;

  /// No description provided for @noWorkOrders.
  ///
  /// In en, this message translates to:
  /// **'No work orders'**
  String get noWorkOrders;

  /// No description provided for @searchSchedules.
  ///
  /// In en, this message translates to:
  /// **'Search schedules…'**
  String get searchSchedules;

  /// No description provided for @noSchedules.
  ///
  /// In en, this message translates to:
  /// **'No schedules'**
  String get noSchedules;

  /// No description provided for @createWo.
  ///
  /// In en, this message translates to:
  /// **'Create WO'**
  String get createWo;

  /// No description provided for @workOrderCreated2.
  ///
  /// In en, this message translates to:
  /// **'Work order #{p0} created'**
  String workOrderCreated2(Object p0);

  /// No description provided for @hello.
  ///
  /// In en, this message translates to:
  /// **'Hello, {p0}'**
  String hello(Object p0);

  /// No description provided for @thisFeatureIsComingSoon.
  ///
  /// In en, this message translates to:
  /// **'This feature is coming soon.'**
  String get thisFeatureIsComingSoon;

  /// No description provided for @markedAllAsRead.
  ///
  /// In en, this message translates to:
  /// **'Marked all as read'**
  String get markedAllAsRead;

  /// No description provided for @markAllRead.
  ///
  /// In en, this message translates to:
  /// **'Mark all read'**
  String get markAllRead;

  /// No description provided for @system.
  ///
  /// In en, this message translates to:
  /// **'System'**
  String get system;

  /// No description provided for @noNotifications.
  ///
  /// In en, this message translates to:
  /// **'No notifications'**
  String get noNotifications;

  /// No description provided for @youAreAllCaughtUp.
  ///
  /// In en, this message translates to:
  /// **'You are all caught up.'**
  String get youAreAllCaughtUp;

  /// No description provided for @pushNeedsFirebaseConfigAddAndroid.
  ///
  /// In en, this message translates to:
  /// **'Push needs Firebase config: add android/app/google-services.json for package com.sheikhgo.fleet, then rebuild. See android/app/GOOGLE_SERVICES.md.'**
  String get pushNeedsFirebaseConfigAddAndroid;

  /// No description provided for @googlePlayServicesIsRequiredFor.
  ///
  /// In en, this message translates to:
  /// **'Google Play Services is required for push. Use an Android emulator with a Google Play system image (not AOSP/Google APIs-only), or a physical device, then retry in Settings.'**
  String get googlePlayServicesIsRequiredFor;

  /// No description provided for @couldNotSetUpPushNotifications.
  ///
  /// In en, this message translates to:
  /// **'Could not set up push notifications ({p0}). Try the Settings toggle again.'**
  String couldNotSetUpPushNotifications(Object p0);

  /// No description provided for @tripDetail.
  ///
  /// In en, this message translates to:
  /// **'Trip detail'**
  String get tripDetail;

  /// No description provided for @viewAlerts.
  ///
  /// In en, this message translates to:
  /// **'View {p0} alerts'**
  String viewAlerts(Object p0);

  /// No description provided for @liveBoard.
  ///
  /// In en, this message translates to:
  /// **'Live board'**
  String get liveBoard;

  /// No description provided for @searchTripCustomerDriver.
  ///
  /// In en, this message translates to:
  /// **'Search trip, customer, driver…'**
  String get searchTripCustomerDriver;

  /// No description provided for @performanceScoreUnavailable.
  ///
  /// In en, this message translates to:
  /// **'Performance score unavailable'**
  String get performanceScoreUnavailable;

  /// No description provided for @myPerformance2.
  ///
  /// In en, this message translates to:
  /// **'My Performance'**
  String get myPerformance2;

  /// No description provided for @fleetRank.
  ///
  /// In en, this message translates to:
  /// **'Fleet rank'**
  String get fleetRank;

  /// No description provided for @safety.
  ///
  /// In en, this message translates to:
  /// **'Safety'**
  String get safety;

  /// No description provided for @fuelEfficiency.
  ///
  /// In en, this message translates to:
  /// **'Fuel efficiency'**
  String get fuelEfficiency;

  /// No description provided for @onTimeDelivery.
  ///
  /// In en, this message translates to:
  /// **'On-time delivery'**
  String get onTimeDelivery;

  /// No description provided for @tripsInPeriod.
  ///
  /// In en, this message translates to:
  /// **'Trips in period'**
  String get tripsInPeriod;

  /// No description provided for @overallScore.
  ///
  /// In en, this message translates to:
  /// **'Overall score'**
  String get overallScore;

  /// No description provided for @personalInformation.
  ///
  /// In en, this message translates to:
  /// **'Personal Information'**
  String get personalInformation;

  /// No description provided for @detailsFromYourAuthenticatedAccount.
  ///
  /// In en, this message translates to:
  /// **'Details from your authenticated account.'**
  String get detailsFromYourAuthenticatedAccount;

  /// No description provided for @darkMode2.
  ///
  /// In en, this message translates to:
  /// **'Dark mode'**
  String get darkMode2;

  /// No description provided for @openAppSettings.
  ///
  /// In en, this message translates to:
  /// **'Open App Settings'**
  String get openAppSettings;

  /// No description provided for @profileHeaderFor.
  ///
  /// In en, this message translates to:
  /// **'Profile header for {p0}{p1}'**
  String profileHeaderFor(Object p0, Object p1);

  /// No description provided for @platformRole.
  ///
  /// In en, this message translates to:
  /// **'Platform role'**
  String get platformRole;

  /// No description provided for @viewDetails.
  ///
  /// In en, this message translates to:
  /// **'View details'**
  String get viewDetails;

  /// No description provided for @activeOrganization.
  ///
  /// In en, this message translates to:
  /// **'Active Organization'**
  String get activeOrganization;

  /// No description provided for @organizationRole.
  ///
  /// In en, this message translates to:
  /// **'Organization role: {p0}'**
  String organizationRole(Object p0);

  /// No description provided for @switchOrganization.
  ///
  /// In en, this message translates to:
  /// **'Switch Organization'**
  String get switchOrganization;

  /// No description provided for @accountStatus.
  ///
  /// In en, this message translates to:
  /// **'Account status'**
  String get accountStatus;

  /// No description provided for @lastLogin.
  ///
  /// In en, this message translates to:
  /// **'Last login'**
  String get lastLogin;

  /// No description provided for @securityVerification.
  ///
  /// In en, this message translates to:
  /// **'Security verification'**
  String get securityVerification;

  /// No description provided for @accountOverview.
  ///
  /// In en, this message translates to:
  /// **'Account Overview'**
  String get accountOverview;

  /// No description provided for @accountPreferences.
  ///
  /// In en, this message translates to:
  /// **'Account & Preferences'**
  String get accountPreferences;

  /// No description provided for @nameContactAndRoleDetails.
  ///
  /// In en, this message translates to:
  /// **'Name, contact and role details'**
  String get nameContactAndRoleDetails;

  /// No description provided for @appSettings.
  ///
  /// In en, this message translates to:
  /// **'App Settings'**
  String get appSettings;

  /// No description provided for @trackingSyncAndPreferences.
  ///
  /// In en, this message translates to:
  /// **'Tracking, sync and preferences'**
  String get trackingSyncAndPreferences;

  /// No description provided for @rolesPermissionsAndDeviceSecurity.
  ///
  /// In en, this message translates to:
  /// **'Roles, permissions and device security'**
  String get rolesPermissionsAndDeviceSecurity;

  /// No description provided for @alertsAndNotificationCenter.
  ///
  /// In en, this message translates to:
  /// **'Alerts and notification center'**
  String get alertsAndNotificationCenter;

  /// No description provided for @languageAndAppearance.
  ///
  /// In en, this message translates to:
  /// **'Language and Appearance'**
  String get languageAndAppearance;

  /// No description provided for @themeAndLanguage.
  ///
  /// In en, this message translates to:
  /// **'Theme and language'**
  String get themeAndLanguage;

  /// No description provided for @checkInAndHistory.
  ///
  /// In en, this message translates to:
  /// **'Check-in and history'**
  String get checkInAndHistory;

  /// No description provided for @fuelHistory.
  ///
  /// In en, this message translates to:
  /// **'Fuel History'**
  String get fuelHistory;

  /// No description provided for @operations.
  ///
  /// In en, this message translates to:
  /// **'Operations'**
  String get operations;

  /// No description provided for @supportAbout.
  ///
  /// In en, this message translates to:
  /// **'Support & About'**
  String get supportAbout;

  /// No description provided for @helpSupport.
  ///
  /// In en, this message translates to:
  /// **'Help & Support'**
  String get helpSupport;

  /// No description provided for @contactSupportOrReportIssue.
  ///
  /// In en, this message translates to:
  /// **'Contact support or report an issue'**
  String get contactSupportOrReportIssue;

  /// No description provided for @howWeCollectAndUseYour.
  ///
  /// In en, this message translates to:
  /// **'How we collect and use your data'**
  String get howWeCollectAndUseYour;

  /// No description provided for @appUsageTerms.
  ///
  /// In en, this message translates to:
  /// **'App usage terms'**
  String get appUsageTerms;

  /// No description provided for @lookForNewerAppVersion.
  ///
  /// In en, this message translates to:
  /// **'Look for a newer app version'**
  String get lookForNewerAppVersion;

  /// No description provided for @environment.
  ///
  /// In en, this message translates to:
  /// **'Environment: {p0}'**
  String environment(Object p0);

  /// No description provided for @report.
  ///
  /// In en, this message translates to:
  /// **'Report'**
  String get report;

  /// No description provided for @from.
  ///
  /// In en, this message translates to:
  /// **'From {p0}'**
  String from(Object p0);

  /// No description provided for @to.
  ///
  /// In en, this message translates to:
  /// **'To {p0}'**
  String to(Object p0);

  /// No description provided for @runReport.
  ///
  /// In en, this message translates to:
  /// **'Run report'**
  String get runReport;

  /// No description provided for @noRowsForThisDateRange.
  ///
  /// In en, this message translates to:
  /// **'No rows for this date range.'**
  String get noRowsForThisDateRange;

  /// No description provided for @device.
  ///
  /// In en, this message translates to:
  /// **'Device'**
  String get device;

  /// No description provided for @findings.
  ///
  /// In en, this message translates to:
  /// **'Findings'**
  String get findings;

  /// No description provided for @reRunChecks.
  ///
  /// In en, this message translates to:
  /// **'Re-run checks'**
  String get reRunChecks;

  /// No description provided for @youAreOfflineEmailAndPhone.
  ///
  /// In en, this message translates to:
  /// **'You are offline. Email and phone still open on your device; in-app sync help is available locally.'**
  String get youAreOfflineEmailAndPhone;

  /// No description provided for @getHelp.
  ///
  /// In en, this message translates to:
  /// **'Get help'**
  String get getHelp;

  /// No description provided for @contactSheikhgoSupportOrYourFleet.
  ///
  /// In en, this message translates to:
  /// **'Contact SheikhGo support or your fleet administrator for account, fleet, or tracking issues.'**
  String get contactSheikhgoSupportOrYourFleet;

  /// No description provided for @contactSupport.
  ///
  /// In en, this message translates to:
  /// **'Contact Support'**
  String get contactSupport;

  /// No description provided for @callSupport.
  ///
  /// In en, this message translates to:
  /// **'Call Support'**
  String get callSupport;

  /// No description provided for @reportProblem.
  ///
  /// In en, this message translates to:
  /// **'Report a Problem'**
  String get reportProblem;

  /// No description provided for @guides.
  ///
  /// In en, this message translates to:
  /// **'Guides'**
  String get guides;

  /// No description provided for @gpsTrackingHelp.
  ///
  /// In en, this message translates to:
  /// **'GPS & Tracking Help'**
  String get gpsTrackingHelp;

  /// No description provided for @gpsTracking.
  ///
  /// In en, this message translates to:
  /// **'GPS & Tracking'**
  String get gpsTracking;

  /// No description provided for @offlineSyncHelp.
  ///
  /// In en, this message translates to:
  /// **'Offline Sync Help'**
  String get offlineSyncHelp;

  /// No description provided for @offlineSynchronization.
  ///
  /// In en, this message translates to:
  /// **'Offline Synchronization'**
  String get offlineSynchronization;

  /// No description provided for @faqs.
  ///
  /// In en, this message translates to:
  /// **'FAQs'**
  String get faqs;

  /// No description provided for @legal.
  ///
  /// In en, this message translates to:
  /// **'Legal'**
  String get legal;

  /// No description provided for @couldNotOpenEmailAppFor.
  ///
  /// In en, this message translates to:
  /// **'Could not open email app for {p0}'**
  String couldNotOpenEmailAppFor(Object p0);

  /// No description provided for @couldNotStartCallTo.
  ///
  /// In en, this message translates to:
  /// **'Could not start a call to {p0}'**
  String couldNotStartCallTo(Object p0);

  /// No description provided for @pushNotificationsTurnedOff.
  ///
  /// In en, this message translates to:
  /// **'Push notifications turned off'**
  String get pushNotificationsTurnedOff;

  /// No description provided for @pushNotificationsEnabled.
  ///
  /// In en, this message translates to:
  /// **'Push notifications enabled'**
  String get pushNotificationsEnabled;

  /// No description provided for @manageYourAccountAppAndTracking.
  ///
  /// In en, this message translates to:
  /// **'Manage your account, app and tracking preferences.'**
  String get manageYourAccountAppAndTracking;

  /// No description provided for @quickSettings.
  ///
  /// In en, this message translates to:
  /// **'Quick Settings'**
  String get quickSettings;

  /// No description provided for @accountSecurity.
  ///
  /// In en, this message translates to:
  /// **'Account & Security'**
  String get accountSecurity;

  /// No description provided for @updateYourAccountPassword.
  ///
  /// In en, this message translates to:
  /// **'Update your account password'**
  String get updateYourAccountPassword;

  /// No description provided for @biometricLock2.
  ///
  /// In en, this message translates to:
  /// **'Biometric Lock'**
  String get biometricLock2;

  /// No description provided for @useFaceIdFingerprintToOpen.
  ///
  /// In en, this message translates to:
  /// **'Use Face ID / fingerprint to open app'**
  String get useFaceIdFingerprintToOpen;

  /// No description provided for @securityCenter.
  ///
  /// In en, this message translates to:
  /// **'Security Center'**
  String get securityCenter;

  /// No description provided for @deviceAppAndAccountSecurity.
  ///
  /// In en, this message translates to:
  /// **'Device, app and account security'**
  String get deviceAppAndAccountSecurity;

  /// No description provided for @trackingSynchronization.
  ///
  /// In en, this message translates to:
  /// **'Tracking & Synchronization'**
  String get trackingSynchronization;

  /// No description provided for @deviceConnectivity.
  ///
  /// In en, this message translates to:
  /// **'Device Connectivity'**
  String get deviceConnectivity;

  /// No description provided for @synchronizationStatusAndDataQueue.
  ///
  /// In en, this message translates to:
  /// **'Synchronization status and data queue'**
  String get synchronizationStatusAndDataQueue;

  /// No description provided for @synced.
  ///
  /// In en, this message translates to:
  /// **'Synced'**
  String get synced;

  /// No description provided for @failed.
  ///
  /// In en, this message translates to:
  /// **'Failed'**
  String get failed;

  /// No description provided for @lastSuccessfulSync.
  ///
  /// In en, this message translates to:
  /// **'Last successful sync: {p0}'**
  String lastSuccessfulSync(Object p0);

  /// No description provided for @locationGps.
  ///
  /// In en, this message translates to:
  /// **'Location & GPS'**
  String get locationGps;

  /// No description provided for @tripsRoutesAndActivityHistory.
  ///
  /// In en, this message translates to:
  /// **'Trips, routes and activity history'**
  String get tripsRoutesAndActivityHistory;

  /// No description provided for @clockInClockOutAndWork.
  ///
  /// In en, this message translates to:
  /// **'Clock in / clock out and work hours'**
  String get clockInClockOutAndWork;

  /// No description provided for @supportInformation.
  ///
  /// In en, this message translates to:
  /// **'Support & Information'**
  String get supportInformation;

  /// No description provided for @getHelpContactSupportOrReport.
  ///
  /// In en, this message translates to:
  /// **'Get help, contact support or report an issue'**
  String get getHelpContactSupportOrReport;

  /// No description provided for @appUsageTermsAndUserResponsibilities.
  ///
  /// In en, this message translates to:
  /// **'App usage terms and user responsibilities'**
  String get appUsageTermsAndUserResponsibilities;

  /// No description provided for @sheikhgoNexus.
  ///
  /// In en, this message translates to:
  /// **'{p0} (SheikhGo Nexus)'**
  String sheikhgoNexus(Object p0);

  /// No description provided for @passwordChangedSuccessfully.
  ///
  /// In en, this message translates to:
  /// **'Password changed successfully'**
  String get passwordChangedSuccessfully;

  /// No description provided for @currentPassword.
  ///
  /// In en, this message translates to:
  /// **'Current Password'**
  String get currentPassword;

  /// No description provided for @newPassword2.
  ///
  /// In en, this message translates to:
  /// **'New Password'**
  String get newPassword2;

  /// No description provided for @confirmNewPassword.
  ///
  /// In en, this message translates to:
  /// **'Confirm New Password'**
  String get confirmNewPassword;

  /// No description provided for @updatePassword2.
  ///
  /// In en, this message translates to:
  /// **'Update Password'**
  String get updatePassword2;

  /// No description provided for @updateRequired.
  ///
  /// In en, this message translates to:
  /// **'Update Required'**
  String get updateRequired;

  /// No description provided for @versionIsRequiredToContinueUsing.
  ///
  /// In en, this message translates to:
  /// **'Version {p0} is required to continue using SheikhGo Tracking. Please update the app from your app store.'**
  String versionIsRequiredToContinueUsing(Object p0);

  /// No description provided for @updateNow.
  ///
  /// In en, this message translates to:
  /// **'Update Now'**
  String get updateNow;

  /// No description provided for @versionIsAvailable.
  ///
  /// In en, this message translates to:
  /// **'Version {p0} is available'**
  String versionIsAvailable(Object p0);

  /// No description provided for @update.
  ///
  /// In en, this message translates to:
  /// **'Update'**
  String get update;

  /// No description provided for @gross.
  ///
  /// In en, this message translates to:
  /// **'Gross {p0}'**
  String gross(Object p0);

  /// No description provided for @noActivityYet.
  ///
  /// In en, this message translates to:
  /// **'No activity yet'**
  String get noActivityYet;

  /// No description provided for @reasonForRejection.
  ///
  /// In en, this message translates to:
  /// **'Reason for rejection'**
  String get reasonForRejection;

  /// No description provided for @acceptTrip.
  ///
  /// In en, this message translates to:
  /// **'Accept trip'**
  String get acceptTrip;

  /// No description provided for @arrivedAtPickup.
  ///
  /// In en, this message translates to:
  /// **'Arrived at pickup'**
  String get arrivedAtPickup;

  /// No description provided for @startTrip.
  ///
  /// In en, this message translates to:
  /// **'Start trip'**
  String get startTrip;

  /// No description provided for @completeTrip.
  ///
  /// In en, this message translates to:
  /// **'Complete trip'**
  String get completeTrip;

  /// No description provided for @pickup.
  ///
  /// In en, this message translates to:
  /// **'Pickup'**
  String get pickup;

  /// No description provided for @dropOff.
  ///
  /// In en, this message translates to:
  /// **'Drop-off'**
  String get dropOff;

  /// No description provided for @rejectTrip.
  ///
  /// In en, this message translates to:
  /// **'Reject trip'**
  String get rejectTrip;

  /// No description provided for @searchTrips.
  ///
  /// In en, this message translates to:
  /// **'Search trips'**
  String get searchTrips;

  /// No description provided for @mapNeedsLocation.
  ///
  /// In en, this message translates to:
  /// **'Map needs a location'**
  String get mapNeedsLocation;

  /// No description provided for @microphonePermissionIsNeededForVoice.
  ///
  /// In en, this message translates to:
  /// **'Microphone permission is needed for voice commands.'**
  String get microphonePermissionIsNeededForVoice;

  /// No description provided for @speechRecognitionIsNotAvailableOn.
  ///
  /// In en, this message translates to:
  /// **'Speech recognition is not available on this device.'**
  String get speechRecognitionIsNotAvailableOn;

  /// No description provided for @sayOrTypeMessageFirst.
  ///
  /// In en, this message translates to:
  /// **'Say or type a message first.'**
  String get sayOrTypeMessageFirst;

  /// No description provided for @savedOfflineWillSyncWhenConnected.
  ///
  /// In en, this message translates to:
  /// **'Saved offline — will sync when connected.'**
  String get savedOfflineWillSyncWhenConnected;

  /// No description provided for @voiceCommands.
  ///
  /// In en, this message translates to:
  /// **'Voice commands'**
  String get voiceCommands;

  /// No description provided for @preparingMicrophone.
  ///
  /// In en, this message translates to:
  /// **'Preparing microphone…'**
  String get preparingMicrophone;

  /// No description provided for @speakInArabicEnglishOrGerman.
  ///
  /// In en, this message translates to:
  /// **'Speak in Arabic, English, or German to send a dispatch message or alert. Uses on-device speech recognition when available.'**
  String get speakInArabicEnglishOrGerman;

  /// No description provided for @recognitionLanguage.
  ///
  /// In en, this message translates to:
  /// **'Recognition language'**
  String get recognitionLanguage;

  /// No description provided for @sendAs.
  ///
  /// In en, this message translates to:
  /// **'Send as'**
  String get sendAs;

  /// No description provided for @auto.
  ///
  /// In en, this message translates to:
  /// **'Auto'**
  String get auto;

  /// No description provided for @message.
  ///
  /// In en, this message translates to:
  /// **'Message'**
  String get message;

  /// No description provided for @transcript.
  ///
  /// In en, this message translates to:
  /// **'Transcript'**
  String get transcript;

  /// No description provided for @editBeforeSending.
  ///
  /// In en, this message translates to:
  /// **'Edit before sending'**
  String get editBeforeSending;

  /// No description provided for @clear.
  ///
  /// In en, this message translates to:
  /// **'Clear'**
  String get clear;

  /// No description provided for @status3.
  ///
  /// In en, this message translates to:
  /// **'Status: {p0}'**
  String status3(Object p0);

  /// No description provided for @languageUrdu.
  ///
  /// In en, this message translates to:
  /// **'Urdu'**
  String get languageUrdu;

  /// No description provided for @gpsBacklogHint.
  ///
  /// In en, this message translates to:
  /// **'Recorded while offline or while the server was busy. They upload automatically; you can also upload them now.'**
  String get gpsBacklogHint;

  /// No description provided for @uploadNow.
  ///
  /// In en, this message translates to:
  /// **'Upload now'**
  String get uploadNow;

  /// No description provided for @sosSendTitle.
  ///
  /// In en, this message translates to:
  /// **'Send SOS?'**
  String get sosSendTitle;

  /// No description provided for @sosSendBody.
  ///
  /// In en, this message translates to:
  /// **'This alerts admin, fleet managers, and the nearest verified team with your live location.'**
  String get sosSendBody;

  /// No description provided for @sosSend.
  ///
  /// In en, this message translates to:
  /// **'Send SOS'**
  String get sosSend;

  /// No description provided for @sosTitle.
  ///
  /// In en, this message translates to:
  /// **'Emergency SOS'**
  String get sosTitle;

  /// No description provided for @sosIntro.
  ///
  /// In en, this message translates to:
  /// **'Press only in a real emergency. Help is dispatched automatically with your GPS speed and recent route.'**
  String get sosIntro;

  /// No description provided for @sosButton.
  ///
  /// In en, this message translates to:
  /// **'SOS'**
  String get sosButton;

  /// No description provided for @sosCallDispatch.
  ///
  /// In en, this message translates to:
  /// **'Call dispatch'**
  String get sosCallDispatch;

  /// No description provided for @sosTextDispatch.
  ///
  /// In en, this message translates to:
  /// **'Text dispatch my location'**
  String get sosTextDispatch;

  /// No description provided for @sosCallEmergency.
  ///
  /// In en, this message translates to:
  /// **'Call emergency services (112)'**
  String get sosCallEmergency;

  /// No description provided for @sosHelpOnTheWay.
  ///
  /// In en, this message translates to:
  /// **'Help is on the way'**
  String get sosHelpOnTheWay;

  /// No description provided for @sosTeam.
  ///
  /// In en, this message translates to:
  /// **'Team: {name}'**
  String sosTeam(String name);

  /// No description provided for @sosEta.
  ///
  /// In en, this message translates to:
  /// **'ETA: ~{minutes} min'**
  String sosEta(int minutes);

  /// No description provided for @attendanceRequestCorrection.
  ///
  /// In en, this message translates to:
  /// **'Request correction'**
  String get attendanceRequestCorrection;

  /// No description provided for @attendanceCorrectionHint.
  ///
  /// In en, this message translates to:
  /// **'Describe the correction needed'**
  String get attendanceCorrectionHint;

  /// No description provided for @submit.
  ///
  /// In en, this message translates to:
  /// **'Submit'**
  String get submit;

  /// No description provided for @save.
  ///
  /// In en, this message translates to:
  /// **'Save'**
  String get save;

  /// No description provided for @attendanceCorrectionSubmitted.
  ///
  /// In en, this message translates to:
  /// **'Correction request submitted'**
  String get attendanceCorrectionSubmitted;

  /// No description provided for @attendanceToday.
  ///
  /// In en, this message translates to:
  /// **'Today\'s Attendance'**
  String get attendanceToday;

  /// No description provided for @attendanceLocationVerified.
  ///
  /// In en, this message translates to:
  /// **'Location verified at clock-in'**
  String get attendanceLocationVerified;

  /// No description provided for @attendanceOverview.
  ///
  /// In en, this message translates to:
  /// **'Overview'**
  String get attendanceOverview;

  /// No description provided for @attendanceHistory.
  ///
  /// In en, this message translates to:
  /// **'History'**
  String get attendanceHistory;

  /// No description provided for @attendanceCorrectTitle.
  ///
  /// In en, this message translates to:
  /// **'Correct · {name}'**
  String attendanceCorrectTitle(String name);

  /// No description provided for @attendancePresent.
  ///
  /// In en, this message translates to:
  /// **'Present'**
  String get attendancePresent;

  /// No description provided for @attendanceAbsent.
  ///
  /// In en, this message translates to:
  /// **'Absent'**
  String get attendanceAbsent;

  /// No description provided for @attendanceLate.
  ///
  /// In en, this message translates to:
  /// **'Late'**
  String get attendanceLate;

  /// No description provided for @attendanceNotes.
  ///
  /// In en, this message translates to:
  /// **'Notes'**
  String get attendanceNotes;

  /// No description provided for @attendanceUpdated.
  ///
  /// In en, this message translates to:
  /// **'Attendance updated'**
  String get attendanceUpdated;

  /// No description provided for @teamAttendance.
  ///
  /// In en, this message translates to:
  /// **'Team Attendance'**
  String get teamAttendance;

  /// No description provided for @attendanceNoDrivers.
  ///
  /// In en, this message translates to:
  /// **'No drivers for this date'**
  String get attendanceNoDrivers;

  /// No description provided for @myTrips.
  ///
  /// In en, this message translates to:
  /// **'My Trips'**
  String get myTrips;

  /// No description provided for @tripNotFound.
  ///
  /// In en, this message translates to:
  /// **'Trip not found'**
  String get tripNotFound;

  /// No description provided for @tripDetails.
  ///
  /// In en, this message translates to:
  /// **'Trip details'**
  String get tripDetails;

  /// No description provided for @tripAlreadyCompleted.
  ///
  /// In en, this message translates to:
  /// **'This trip is already completed.'**
  String get tripAlreadyCompleted;

  /// No description provided for @tripNavigate.
  ///
  /// In en, this message translates to:
  /// **'Navigate'**
  String get tripNavigate;

  /// No description provided for @relativeJustNow.
  ///
  /// In en, this message translates to:
  /// **'just now'**
  String get relativeJustNow;

  /// No description provided for @relativeMinutesAgo.
  ///
  /// In en, this message translates to:
  /// **'{count} min ago'**
  String relativeMinutesAgo(int count);

  /// No description provided for @relativeHoursAgo.
  ///
  /// In en, this message translates to:
  /// **'{count} h ago'**
  String relativeHoursAgo(int count);

  /// No description provided for @relativeDaysAgo.
  ///
  /// In en, this message translates to:
  /// **'{count} d ago'**
  String relativeDaysAgo(int count);

  /// No description provided for @settings.
  ///
  /// In en, this message translates to:
  /// **'Settings'**
  String get settings;

  /// No description provided for @account.
  ///
  /// In en, this message translates to:
  /// **'Account'**
  String get account;

  /// No description provided for @appearance.
  ///
  /// In en, this message translates to:
  /// **'Appearance'**
  String get appearance;

  /// No description provided for @security.
  ///
  /// In en, this message translates to:
  /// **'Security'**
  String get security;

  /// No description provided for @activity.
  ///
  /// In en, this message translates to:
  /// **'Activity'**
  String get activity;

  /// No description provided for @appSection.
  ///
  /// In en, this message translates to:
  /// **'App'**
  String get appSection;

  /// No description provided for @darkMode.
  ///
  /// In en, this message translates to:
  /// **'Dark Mode'**
  String get darkMode;

  /// No description provided for @darkModeSubtitle.
  ///
  /// In en, this message translates to:
  /// **'Switch to dark theme'**
  String get darkModeSubtitle;

  /// No description provided for @language.
  ///
  /// In en, this message translates to:
  /// **'Language'**
  String get language;

  /// No description provided for @languageSubtitle.
  ///
  /// In en, this message translates to:
  /// **'App display language'**
  String get languageSubtitle;

  /// No description provided for @languageEnglish.
  ///
  /// In en, this message translates to:
  /// **'English'**
  String get languageEnglish;

  /// No description provided for @languageArabic.
  ///
  /// In en, this message translates to:
  /// **'Arabic'**
  String get languageArabic;

  /// No description provided for @biometricLock.
  ///
  /// In en, this message translates to:
  /// **'Biometric lock'**
  String get biometricLock;

  /// No description provided for @biometricLockSubtitle.
  ///
  /// In en, this message translates to:
  /// **'Require Face ID / fingerprint to open the app'**
  String get biometricLockSubtitle;

  /// No description provided for @biometricUnavailable.
  ///
  /// In en, this message translates to:
  /// **'Biometrics are not available on this device'**
  String get biometricUnavailable;

  /// No description provided for @biometricEnableFailed.
  ///
  /// In en, this message translates to:
  /// **'Could not enable biometric lock'**
  String get biometricEnableFailed;

  /// No description provided for @unlockTitle.
  ///
  /// In en, this message translates to:
  /// **'Unlock SheikhGo Tracking'**
  String get unlockTitle;

  /// No description provided for @unlockSubtitle.
  ///
  /// In en, this message translates to:
  /// **'Authenticate to continue'**
  String get unlockSubtitle;

  /// No description provided for @unlockAction.
  ///
  /// In en, this message translates to:
  /// **'Unlock'**
  String get unlockAction;

  /// No description provided for @unlockSignOut.
  ///
  /// In en, this message translates to:
  /// **'Sign out'**
  String get unlockSignOut;

  /// No description provided for @offlineQueue.
  ///
  /// In en, this message translates to:
  /// **'Sync & Connectivity'**
  String get offlineQueue;

  /// No description provided for @offlineQueueSubtitle.
  ///
  /// In en, this message translates to:
  /// **'Pending, synced & failed items'**
  String get offlineQueueSubtitle;

  /// No description provided for @syncConnectivity.
  ///
  /// In en, this message translates to:
  /// **'Sync & Connectivity'**
  String get syncConnectivity;

  /// No description provided for @syncConnectivitySubtitle.
  ///
  /// In en, this message translates to:
  /// **'Pending, synced & failed items'**
  String get syncConnectivitySubtitle;

  /// No description provided for @syncPendingSubtitle.
  ///
  /// In en, this message translates to:
  /// **'{count} pending action(s)'**
  String syncPendingSubtitle(int count);

  /// No description provided for @notificationsSection.
  ///
  /// In en, this message translates to:
  /// **'Notifications'**
  String get notificationsSection;

  /// No description provided for @securityPrivacy.
  ///
  /// In en, this message translates to:
  /// **'Security & Privacy'**
  String get securityPrivacy;

  /// No description provided for @securityPermissions.
  ///
  /// In en, this message translates to:
  /// **'Security & Permissions'**
  String get securityPermissions;

  /// No description provided for @securityPermissionsSubtitle.
  ///
  /// In en, this message translates to:
  /// **'Roles and access for your account'**
  String get securityPermissionsSubtitle;

  /// No description provided for @securityPermissionsFootnote.
  ///
  /// In en, this message translates to:
  /// **'Access is granted by your company administrator. The server enforces permissions on every request.'**
  String get securityPermissionsFootnote;

  /// No description provided for @securityLevelHint.
  ///
  /// In en, this message translates to:
  /// **'Access level: {level}'**
  String securityLevelHint(String level);

  /// No description provided for @rolesSection.
  ///
  /// In en, this message translates to:
  /// **'Roles'**
  String get rolesSection;

  /// No description provided for @permissionCategories.
  ///
  /// In en, this message translates to:
  /// **'Permission categories'**
  String get permissionCategories;

  /// No description provided for @securityDiagnostics.
  ///
  /// In en, this message translates to:
  /// **'Security Diagnostics'**
  String get securityDiagnostics;

  /// No description provided for @securityDiagnosticsSubtitle.
  ///
  /// In en, this message translates to:
  /// **'Root, jailbreak, emulator, pinning'**
  String get securityDiagnosticsSubtitle;

  /// No description provided for @locationTracking.
  ///
  /// In en, this message translates to:
  /// **'Location & Tracking'**
  String get locationTracking;

  /// No description provided for @locationTrackingSubtitle.
  ///
  /// In en, this message translates to:
  /// **'Permissions, status & battery guidance'**
  String get locationTrackingSubtitle;

  /// No description provided for @locationTrackingActive.
  ///
  /// In en, this message translates to:
  /// **'Live tracking is active'**
  String get locationTrackingActive;

  /// No description provided for @locationTrackingIdle.
  ///
  /// In en, this message translates to:
  /// **'Tracking is not active on this device'**
  String get locationTrackingIdle;

  /// No description provided for @locationPermissions.
  ///
  /// In en, this message translates to:
  /// **'Permissions'**
  String get locationPermissions;

  /// No description provided for @locationWhenInUse.
  ///
  /// In en, this message translates to:
  /// **'When in use'**
  String get locationWhenInUse;

  /// No description provided for @locationAlways.
  ///
  /// In en, this message translates to:
  /// **'Always (background)'**
  String get locationAlways;

  /// No description provided for @locationServices.
  ///
  /// In en, this message translates to:
  /// **'Device location'**
  String get locationServices;

  /// No description provided for @onLabel.
  ///
  /// In en, this message translates to:
  /// **'On'**
  String get onLabel;

  /// No description provided for @offLabel.
  ///
  /// In en, this message translates to:
  /// **'Off'**
  String get offLabel;

  /// No description provided for @openSystemSettings.
  ///
  /// In en, this message translates to:
  /// **'Open system Settings'**
  String get openSystemSettings;

  /// No description provided for @trackingStatus.
  ///
  /// In en, this message translates to:
  /// **'Tracking status'**
  String get trackingStatus;

  /// No description provided for @status.
  ///
  /// In en, this message translates to:
  /// **'Status'**
  String get status;

  /// No description provided for @active.
  ///
  /// In en, this message translates to:
  /// **'Active'**
  String get active;

  /// No description provided for @inactive.
  ///
  /// In en, this message translates to:
  /// **'Inactive'**
  String get inactive;

  /// No description provided for @lastUpdate.
  ///
  /// In en, this message translates to:
  /// **'Last update'**
  String get lastUpdate;

  /// No description provided for @notAvailable.
  ///
  /// In en, this message translates to:
  /// **'Not available'**
  String get notAvailable;

  /// No description provided for @vehicleIdLabel.
  ///
  /// In en, this message translates to:
  /// **'Vehicle'**
  String get vehicleIdLabel;

  /// No description provided for @queuedPoints.
  ///
  /// In en, this message translates to:
  /// **'Queued GPS points'**
  String get queuedPoints;

  /// No description provided for @batteryGuidance.
  ///
  /// In en, this message translates to:
  /// **'Battery guidance'**
  String get batteryGuidance;

  /// No description provided for @batteryGuidanceBody.
  ///
  /// In en, this message translates to:
  /// **'Keep location set to Always while on duty. Avoid aggressive battery savers for SheikhGo. Use Low Power modes only when dispatch confirms tracking may pause.'**
  String get batteryGuidanceBody;

  /// No description provided for @openLiveMap.
  ///
  /// In en, this message translates to:
  /// **'Open live map'**
  String get openLiveMap;

  /// No description provided for @trackingMandatoryHint.
  ///
  /// In en, this message translates to:
  /// **'Live tracking is required for active trips. Contact dispatch if you need to pause company tracking.'**
  String get trackingMandatoryHint;

  /// No description provided for @stopTracking.
  ///
  /// In en, this message translates to:
  /// **'Stop tracking'**
  String get stopTracking;

  /// No description provided for @profileAccount.
  ///
  /// In en, this message translates to:
  /// **'PROFILE & ACCOUNT'**
  String get profileAccount;

  /// No description provided for @appInformation.
  ///
  /// In en, this message translates to:
  /// **'App Information'**
  String get appInformation;

  /// No description provided for @offlineBannerOffline.
  ///
  /// In en, this message translates to:
  /// **'You are offline'**
  String get offlineBannerOffline;

  /// No description provided for @offlineBannerQueued.
  ///
  /// In en, this message translates to:
  /// **'{count} queued'**
  String offlineBannerQueued(int count);

  /// No description provided for @offlineBannerGpsQueued.
  ///
  /// In en, this message translates to:
  /// **'{count} GPS point(s) waiting to upload'**
  String offlineBannerGpsQueued(int count);

  /// No description provided for @offlineBannerPending.
  ///
  /// In en, this message translates to:
  /// **'{count} action(s) waiting to sync'**
  String offlineBannerPending(int count);

  /// No description provided for @sync.
  ///
  /// In en, this message translates to:
  /// **'Sync'**
  String get sync;

  /// No description provided for @syncNow.
  ///
  /// In en, this message translates to:
  /// **'Sync now'**
  String get syncNow;

  /// No description provided for @syncedItems.
  ///
  /// In en, this message translates to:
  /// **'Synced {count} item(s)'**
  String syncedItems(int count);

  /// No description provided for @online.
  ///
  /// In en, this message translates to:
  /// **'Online'**
  String get online;

  /// No description provided for @offline.
  ///
  /// In en, this message translates to:
  /// **'Offline'**
  String get offline;

  /// No description provided for @offlineOnlineHint.
  ///
  /// In en, this message translates to:
  /// **'Pending actions sync automatically when connected'**
  String get offlineOnlineHint;

  /// No description provided for @offlineOfflineHint.
  ///
  /// In en, this message translates to:
  /// **'Actions are saved locally until connection returns'**
  String get offlineOfflineHint;

  /// No description provided for @pendingSection.
  ///
  /// In en, this message translates to:
  /// **'Pending ({count})'**
  String pendingSection(int count);

  /// No description provided for @nothingPending.
  ///
  /// In en, this message translates to:
  /// **'Nothing waiting to sync.'**
  String get nothingPending;

  /// No description provided for @conflictsSection.
  ///
  /// In en, this message translates to:
  /// **'Conflicts (needs review)'**
  String get conflictsSection;

  /// No description provided for @conflictsHint.
  ///
  /// In en, this message translates to:
  /// **'Server rejected these after reconnect. Remove after checking ERP state.'**
  String get conflictsHint;

  /// No description provided for @retry.
  ///
  /// In en, this message translates to:
  /// **'Retry'**
  String get retry;

  /// No description provided for @retryAllFailed.
  ///
  /// In en, this message translates to:
  /// **'Retry all failed'**
  String get retryAllFailed;

  /// No description provided for @retryStarted.
  ///
  /// In en, this message translates to:
  /// **'Retry started — check remaining items'**
  String get retryStarted;

  /// No description provided for @signOut.
  ///
  /// In en, this message translates to:
  /// **'Sign Out'**
  String get signOut;

  /// No description provided for @signOutConfirmTitle.
  ///
  /// In en, this message translates to:
  /// **'Sign out'**
  String get signOutConfirmTitle;

  /// No description provided for @signOutConfirmBody.
  ///
  /// In en, this message translates to:
  /// **'Are you sure you want to sign out?'**
  String get signOutConfirmBody;

  /// No description provided for @cancel.
  ///
  /// In en, this message translates to:
  /// **'Cancel'**
  String get cancel;

  /// No description provided for @environmentLabel.
  ///
  /// In en, this message translates to:
  /// **'Environment: {env}'**
  String environmentLabel(String env);

  /// No description provided for @changePassword.
  ///
  /// In en, this message translates to:
  /// **'Change Password'**
  String get changePassword;

  /// No description provided for @pushNotifications.
  ///
  /// In en, this message translates to:
  /// **'Push notifications'**
  String get pushNotifications;

  /// No description provided for @pushNotificationsOn.
  ///
  /// In en, this message translates to:
  /// **'Trip alerts and dispatch messages'**
  String get pushNotificationsOn;

  /// No description provided for @pushNotificationsOff.
  ///
  /// In en, this message translates to:
  /// **'Off — you will not receive push alerts'**
  String get pushNotificationsOff;

  /// No description provided for @dismissWarning.
  ///
  /// In en, this message translates to:
  /// **'Dismiss warning'**
  String get dismissWarning;

  /// No description provided for @securityStatus.
  ///
  /// In en, this message translates to:
  /// **'Security Diagnostics'**
  String get securityStatus;

  /// No description provided for @securityStatusSubtitle.
  ///
  /// In en, this message translates to:
  /// **'Root, jailbreak, emulator, pinning'**
  String get securityStatusSubtitle;

  /// No description provided for @backgroundGps.
  ///
  /// In en, this message translates to:
  /// **'Location & Tracking'**
  String get backgroundGps;

  /// No description provided for @backgroundGpsSubtitle.
  ///
  /// In en, this message translates to:
  /// **'Permissions, status & battery guidance'**
  String get backgroundGpsSubtitle;

  /// No description provided for @backgroundGpsStopped.
  ///
  /// In en, this message translates to:
  /// **'Background GPS stopped'**
  String get backgroundGpsStopped;

  /// No description provided for @activityTimeline.
  ///
  /// In en, this message translates to:
  /// **'Activity Timeline'**
  String get activityTimeline;

  /// No description provided for @activityTimelineSubtitle.
  ///
  /// In en, this message translates to:
  /// **'View your trip and attendance history'**
  String get activityTimelineSubtitle;

  /// No description provided for @attendance.
  ///
  /// In en, this message translates to:
  /// **'Attendance'**
  String get attendance;

  /// No description provided for @attendanceSubtitle.
  ///
  /// In en, this message translates to:
  /// **'Clock in / clock out'**
  String get attendanceSubtitle;

  /// No description provided for @privacyPolicy.
  ///
  /// In en, this message translates to:
  /// **'Privacy Policy'**
  String get privacyPolicy;

  /// No description provided for @termsOfService.
  ///
  /// In en, this message translates to:
  /// **'Terms of Service'**
  String get termsOfService;

  /// No description provided for @version.
  ///
  /// In en, this message translates to:
  /// **'App Version'**
  String get version;

  /// No description provided for @checkForUpdates.
  ///
  /// In en, this message translates to:
  /// **'Check for Updates'**
  String get checkForUpdates;

  /// No description provided for @openInBrowser.
  ///
  /// In en, this message translates to:
  /// **'Open in browser'**
  String get openInBrowser;

  /// No description provided for @viewHostedVersion.
  ///
  /// In en, this message translates to:
  /// **'View hosted version'**
  String get viewHostedVersion;

  /// No description provided for @legalEffectiveDate.
  ///
  /// In en, this message translates to:
  /// **'Effective {date}'**
  String legalEffectiveDate(String date);

  /// No description provided for @termsShort.
  ///
  /// In en, this message translates to:
  /// **'Terms'**
  String get termsShort;

  /// No description provided for @privacyShort.
  ///
  /// In en, this message translates to:
  /// **'Privacy'**
  String get privacyShort;

  /// No description provided for @clockedInSuccess.
  ///
  /// In en, this message translates to:
  /// **'Clocked in successfully'**
  String get clockedInSuccess;

  /// No description provided for @clockedOutSuccess.
  ///
  /// In en, this message translates to:
  /// **'Clocked out successfully'**
  String get clockedOutSuccess;

  /// No description provided for @noAttendanceRecords.
  ///
  /// In en, this message translates to:
  /// **'No attendance records'**
  String get noAttendanceRecords;

  /// No description provided for @checkIn.
  ///
  /// In en, this message translates to:
  /// **'Check In'**
  String get checkIn;

  /// No description provided for @checkOut.
  ///
  /// In en, this message translates to:
  /// **'Check Out'**
  String get checkOut;

  /// No description provided for @checkInCaps.
  ///
  /// In en, this message translates to:
  /// **'CHECK IN'**
  String get checkInCaps;

  /// No description provided for @checkOutCaps.
  ///
  /// In en, this message translates to:
  /// **'CHECK OUT'**
  String get checkOutCaps;

  /// No description provided for @checkedIn.
  ///
  /// In en, this message translates to:
  /// **'Checked In'**
  String get checkedIn;

  /// No description provided for @notCheckedIn.
  ///
  /// In en, this message translates to:
  /// **'Not checked in'**
  String get notCheckedIn;

  /// No description provided for @stopTrackingTitle.
  ///
  /// In en, this message translates to:
  /// **'Stop background GPS?'**
  String get stopTrackingTitle;

  /// No description provided for @stopTrackingBody.
  ///
  /// In en, this message translates to:
  /// **'Live location sharing with dispatch will stop until you start tracking again.'**
  String get stopTrackingBody;

  /// No description provided for @stop.
  ///
  /// In en, this message translates to:
  /// **'Stop'**
  String get stop;

  /// No description provided for @flLiveTrackingActive.
  ///
  /// In en, this message translates to:
  /// **'Live tracking active'**
  String get flLiveTrackingActive;

  /// No description provided for @flLiveReconnecting.
  ///
  /// In en, this message translates to:
  /// **'Live feed reconnecting'**
  String get flLiveReconnecting;

  /// No description provided for @flOnlineOfTotal.
  ///
  /// In en, this message translates to:
  /// **'{p0} of {p1} vehicles online'**
  String flOnlineOfTotal(Object p0, Object p1);

  /// No description provided for @flBadgeLive.
  ///
  /// In en, this message translates to:
  /// **'LIVE'**
  String get flBadgeLive;

  /// No description provided for @flBadgeSync.
  ///
  /// In en, this message translates to:
  /// **'SYNC'**
  String get flBadgeSync;

  /// No description provided for @flCriticalAlertsNeedAttention.
  ///
  /// In en, this message translates to:
  /// **'{p0} critical alerts need attention'**
  String flCriticalAlertsNeedAttention(Object p0);

  /// No description provided for @flSearchHint.
  ///
  /// In en, this message translates to:
  /// **'Search plate, driver, company…'**
  String get flSearchHint;

  /// No description provided for @flVehiclesCount.
  ///
  /// In en, this message translates to:
  /// **'VEHICLES · {p0}'**
  String flVehiclesCount(Object p0);

  /// No description provided for @flVehiclesFiltered.
  ///
  /// In en, this message translates to:
  /// **'VEHICLES · {p0} of {p1}'**
  String flVehiclesFiltered(Object p0, Object p1);

  /// No description provided for @flSortLabel.
  ///
  /// In en, this message translates to:
  /// **'Sort: {p0}'**
  String flSortLabel(Object p0);

  /// No description provided for @flSortTitle.
  ///
  /// In en, this message translates to:
  /// **'Sort vehicles'**
  String get flSortTitle;

  /// No description provided for @flSortName.
  ///
  /// In en, this message translates to:
  /// **'Name'**
  String get flSortName;

  /// No description provided for @flTrackLive.
  ///
  /// In en, this message translates to:
  /// **'Track live'**
  String get flTrackLive;

  /// No description provided for @flDetails.
  ///
  /// In en, this message translates to:
  /// **'Details'**
  String get flDetails;

  /// No description provided for @flNotReportingSince.
  ///
  /// In en, this message translates to:
  /// **'Not reporting since {p0}'**
  String flNotReportingSince(Object p0);

  /// No description provided for @flNoTrackerInstalled.
  ///
  /// In en, this message translates to:
  /// **'No GPS tracker installed'**
  String get flNoTrackerInstalled;

  /// No description provided for @flAwaitingFirstFix.
  ///
  /// In en, this message translates to:
  /// **'Tracker installed · waiting for first GPS fix'**
  String get flAwaitingFirstFix;

  /// No description provided for @flNoGps.
  ///
  /// In en, this message translates to:
  /// **'No GPS'**
  String get flNoGps;

  /// No description provided for @flLastGps.
  ///
  /// In en, this message translates to:
  /// **'Last GPS'**
  String get flLastGps;

  /// No description provided for @flDeviceBattery.
  ///
  /// In en, this message translates to:
  /// **'Device battery'**
  String get flDeviceBattery;

  /// No description provided for @flTodayDistance.
  ///
  /// In en, this message translates to:
  /// **'Today · distance'**
  String get flTodayDistance;

  /// No description provided for @flStops.
  ///
  /// In en, this message translates to:
  /// **'Stops'**
  String get flStops;

  /// No description provided for @flDriveTime.
  ///
  /// In en, this message translates to:
  /// **'Drive time'**
  String get flDriveTime;

  /// No description provided for @flRouteHistory.
  ///
  /// In en, this message translates to:
  /// **'Route history'**
  String get flRouteHistory;

  /// No description provided for @flNoDriverPhone.
  ///
  /// In en, this message translates to:
  /// **'No driver phone'**
  String get flNoDriverPhone;

  /// No description provided for @flVehicleDetails.
  ///
  /// In en, this message translates to:
  /// **'Vehicle details'**
  String get flVehicleDetails;

  /// No description provided for @flRecenter.
  ///
  /// In en, this message translates to:
  /// **'Recenter on vehicle'**
  String get flRecenter;

  /// No description provided for @flStale.
  ///
  /// In en, this message translates to:
  /// **'Stale'**
  String get flStale;

  /// No description provided for @flNotifications.
  ///
  /// In en, this message translates to:
  /// **'Notifications'**
  String get flNotifications;

  /// No description provided for @flSynced.
  ///
  /// In en, this message translates to:
  /// **'synced {p0}'**
  String flSynced(Object p0);

  /// No description provided for @flOfflineHint.
  ///
  /// In en, this message translates to:
  /// **'No live position — showing last known location'**
  String get flOfflineHint;

  /// No description provided for @flNoPositionYet.
  ///
  /// In en, this message translates to:
  /// **'No position yet for this vehicle'**
  String get flNoPositionYet;

  /// No description provided for @flView.
  ///
  /// In en, this message translates to:
  /// **'View'**
  String get flView;

  /// No description provided for @ncTitle.
  ///
  /// In en, this message translates to:
  /// **'Notification Center'**
  String get ncTitle;

  /// No description provided for @ncToday.
  ///
  /// In en, this message translates to:
  /// **'Today'**
  String get ncToday;

  /// No description provided for @ncEarlier.
  ///
  /// In en, this message translates to:
  /// **'Earlier'**
  String get ncEarlier;

  /// No description provided for @ncIgnition.
  ///
  /// In en, this message translates to:
  /// **'Ignition {p0}'**
  String ncIgnition(Object p0);

  /// No description provided for @ncEventsGrouped.
  ///
  /// In en, this message translates to:
  /// **'{p0} events grouped · {p1}'**
  String ncEventsGrouped(Object p0, Object p1);

  /// No description provided for @ncAlertsBanner.
  ///
  /// In en, this message translates to:
  /// **'{p0, plural, =1{1 alert needs attention} other{{p0} alerts need attention}}'**
  String ncAlertsBanner(int p0);

  /// No description provided for @ncAlertsBannerBody.
  ///
  /// In en, this message translates to:
  /// **'Acknowledge them in Alerts so escalation stops.'**
  String get ncAlertsBannerBody;

  /// No description provided for @ncViewAlerts.
  ///
  /// In en, this message translates to:
  /// **'View alerts'**
  String get ncViewAlerts;

  /// No description provided for @ncCritical.
  ///
  /// In en, this message translates to:
  /// **'CRITICAL'**
  String get ncCritical;

  /// No description provided for @ncWarning.
  ///
  /// In en, this message translates to:
  /// **'WARNING'**
  String get ncWarning;

  /// No description provided for @ncNothingInFilter.
  ///
  /// In en, this message translates to:
  /// **'Nothing here for this filter'**
  String get ncNothingInFilter;

  /// No description provided for @onboardingSkip.
  ///
  /// In en, this message translates to:
  /// **'Skip'**
  String get onboardingSkip;

  /// No description provided for @otpCodeSent.
  ///
  /// In en, this message translates to:
  /// **'Verification code sent'**
  String get otpCodeSent;

  /// No description provided for @otpTitle.
  ///
  /// In en, this message translates to:
  /// **'Verification Code'**
  String get otpTitle;

  /// No description provided for @otpEnterCodeSentTo.
  ///
  /// In en, this message translates to:
  /// **'Enter the 6-digit code sent to'**
  String get otpEnterCodeSentTo;

  /// No description provided for @otpVerified.
  ///
  /// In en, this message translates to:
  /// **'Verified'**
  String get otpVerified;

  /// No description provided for @otpVerifyContinue.
  ///
  /// In en, this message translates to:
  /// **'Verify & Continue'**
  String get otpVerifyContinue;

  /// No description provided for @otpNoCode.
  ///
  /// In en, this message translates to:
  /// **'Didn\'t receive the code? '**
  String get otpNoCode;

  /// No description provided for @otpResendIn.
  ///
  /// In en, this message translates to:
  /// **'Resend in {seconds}s'**
  String otpResendIn(int seconds);

  /// No description provided for @otpResendCode.
  ///
  /// In en, this message translates to:
  /// **'Resend Code'**
  String get otpResendCode;

  /// No description provided for @otpEncrypted.
  ///
  /// In en, this message translates to:
  /// **'End-to-end encrypted verification'**
  String get otpEncrypted;

  /// No description provided for @fuelNoReadings.
  ///
  /// In en, this message translates to:
  /// **'No fuel readings yet.'**
  String get fuelNoReadings;

  /// No description provided for @fuelNoRefills.
  ///
  /// In en, this message translates to:
  /// **'No refueling events detected.'**
  String get fuelNoRefills;

  /// No description provided for @fuelCurrentLevel.
  ///
  /// In en, this message translates to:
  /// **'Current Fuel Level'**
  String get fuelCurrentLevel;

  /// No description provided for @fuelNoData.
  ///
  /// In en, this message translates to:
  /// **'No fuel data available.'**
  String get fuelNoData;

  /// No description provided for @dashQuickFleetFilter.
  ///
  /// In en, this message translates to:
  /// **'Quick fleet filter'**
  String get dashQuickFleetFilter;

  /// No description provided for @dashActivePercent.
  ///
  /// In en, this message translates to:
  /// **'{percent}% active'**
  String dashActivePercent(Object percent);

  /// No description provided for @earnWeekendBonusTitle.
  ///
  /// In en, this message translates to:
  /// **'Weekend VIP chauffeur bonus'**
  String get earnWeekendBonusTitle;

  /// No description provided for @earnWeekendTripsOf.
  ///
  /// In en, this message translates to:
  /// **' / {target} weekend trips'**
  String earnWeekendTripsOf(Object target);

  /// No description provided for @payoutConfirmTitle.
  ///
  /// In en, this message translates to:
  /// **'Confirm Payout'**
  String get payoutConfirmTitle;

  /// No description provided for @payoutConfirmBody.
  ///
  /// In en, this message translates to:
  /// **'Transfer PKR {amount} to {bank}?\nAccount: {iban}\n\nProcessing fee: PKR 0.00 (Free)'**
  String payoutConfirmBody(String amount, String bank, String iban);

  /// No description provided for @confirm.
  ///
  /// In en, this message translates to:
  /// **'Confirm'**
  String get confirm;

  /// No description provided for @payoutDone.
  ///
  /// In en, this message translates to:
  /// **'PKR {amount} transferred to {bank}'**
  String payoutDone(String amount, String bank);

  /// No description provided for @payoutFailed.
  ///
  /// In en, this message translates to:
  /// **'Payout failed: {error}'**
  String payoutFailed(String error);

  /// No description provided for @payoutTitle.
  ///
  /// In en, this message translates to:
  /// **'Instant Payout'**
  String get payoutTitle;

  /// No description provided for @payoutRaastNetwork.
  ///
  /// In en, this message translates to:
  /// **'SBP RAAST NETWORK'**
  String get payoutRaastNetwork;

  /// No description provided for @payoutWalletTitle.
  ///
  /// In en, this message translates to:
  /// **'Instant Wallet Payout'**
  String get payoutWalletTitle;

  /// No description provided for @payoutWalletBody.
  ///
  /// In en, this message translates to:
  /// **'Direct settlement to your registered bank account with instant ledger clearance.'**
  String get payoutWalletBody;

  /// No description provided for @payoutAvailable.
  ///
  /// In en, this message translates to:
  /// **'Available for Instant Withdrawal'**
  String get payoutAvailable;

  /// No description provided for @payoutDailyCap.
  ///
  /// In en, this message translates to:
  /// **'Daily Cap: PKR {amount}'**
  String payoutDailyCap(String amount);

  /// No description provided for @payoutTransferAmount.
  ///
  /// In en, this message translates to:
  /// **'Transfer Amount'**
  String get payoutTransferAmount;

  /// No description provided for @payoutTransferTo.
  ///
  /// In en, this message translates to:
  /// **'Transfer To'**
  String get payoutTransferTo;

  /// No description provided for @payoutManageBanks.
  ///
  /// In en, this message translates to:
  /// **'Manage Banks'**
  String get payoutManageBanks;

  /// No description provided for @payoutLedgerSummary.
  ///
  /// In en, this message translates to:
  /// **'Payout Ledger Summary'**
  String get payoutLedgerSummary;

  /// No description provided for @payoutNetCredited.
  ///
  /// In en, this message translates to:
  /// **'Net Credited Amount'**
  String get payoutNetCredited;

  /// No description provided for @payoutEscrowNote.
  ///
  /// In en, this message translates to:
  /// **'Guaranteed by SheikhGo Fleet Escrow under Commercial Transport Directive'**
  String get payoutEscrowNote;

  /// No description provided for @cargoSynced.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{Synced 1 offline update} other{Synced {count} offline updates}}'**
  String cargoSynced(int count);

  /// No description provided for @cargoSyncFailed.
  ///
  /// In en, this message translates to:
  /// **'Unable to sync offline updates: {error}'**
  String cargoSyncFailed(String error);

  /// No description provided for @cargoIssuesTitle.
  ///
  /// In en, this message translates to:
  /// **'Offline updates needing attention'**
  String get cargoIssuesTitle;

  /// No description provided for @cargoReadQueueFailed.
  ///
  /// In en, this message translates to:
  /// **'Unable to read offline updates: {error}'**
  String cargoReadQueueFailed(String error);

  /// No description provided for @cargoAppTitle.
  ///
  /// In en, this message translates to:
  /// **'CargoClear ERP'**
  String get cargoAppTitle;

  /// No description provided for @cargoPendingOffline.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 pending offline update} other{{count} pending offline updates}}'**
  String cargoPendingOffline(int count);

  /// No description provided for @cargoQueuedTapToSync.
  ///
  /// In en, this message translates to:
  /// **'Queued in Hive — tap to sync'**
  String get cargoQueuedTapToSync;

  /// No description provided for @cargoNeedsAttention.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 offline update needs attention} other{{count} offline updates need attention}}'**
  String cargoNeedsAttention(int count);

  /// No description provided for @cargoQueueFailed.
  ///
  /// In en, this message translates to:
  /// **'Offline queue could not be processed'**
  String get cargoQueueFailed;

  /// No description provided for @cargoNoShipments.
  ///
  /// In en, this message translates to:
  /// **'No shipments available.'**
  String get cargoNoShipments;

  /// No description provided for @cargoDetailLoadFailed.
  ///
  /// In en, this message translates to:
  /// **'Unable to load shipment details.'**
  String get cargoDetailLoadFailed;

  /// No description provided for @cargoOrigin.
  ///
  /// In en, this message translates to:
  /// **'Origin'**
  String get cargoOrigin;

  /// No description provided for @cargoRouteSummary.
  ///
  /// In en, this message translates to:
  /// **'{mode} · {origin} → {destination}\nRef: {reference}'**
  String cargoRouteSummary(
      String mode, String origin, String destination, String reference);

  /// No description provided for @cargoUpdateStatusTitle.
  ///
  /// In en, this message translates to:
  /// **'Update Status (Offline-Ready)'**
  String get cargoUpdateStatusTitle;

  /// No description provided for @cargoSubmitUpdate.
  ///
  /// In en, this message translates to:
  /// **'Submit Update'**
  String get cargoSubmitUpdate;

  /// No description provided for @cargoTrackingTimeline.
  ///
  /// In en, this message translates to:
  /// **'Tracking Timeline'**
  String get cargoTrackingTimeline;

  /// No description provided for @safetyTitle.
  ///
  /// In en, this message translates to:
  /// **'Safety & Fatigue'**
  String get safetyTitle;

  /// No description provided for @safetyExecIndex.
  ///
  /// In en, this message translates to:
  /// **'EXECUTIVE SAFETY INDEX'**
  String get safetyExecIndex;

  /// No description provided for @safetyOverall.
  ///
  /// In en, this message translates to:
  /// **'Overall performance {score}'**
  String safetyOverall(Object score);

  /// No description provided for @safetyPartialData.
  ///
  /// In en, this message translates to:
  /// **'Partial telematics data for this period.'**
  String get safetyPartialData;

  /// No description provided for @safetyNotOnShift.
  ///
  /// In en, this message translates to:
  /// **'Not on shift. Clock in from Attendance to track duty hours.'**
  String get safetyNotOnShift;

  /// No description provided for @safetyHoursToday.
  ///
  /// In en, this message translates to:
  /// **'Hours on shift today'**
  String get safetyHoursToday;

  /// No description provided for @safetyCameraTitle.
  ///
  /// In en, this message translates to:
  /// **'Camera fatigue monitor'**
  String get safetyCameraTitle;

  /// No description provided for @safetyCameraBody.
  ///
  /// In en, this message translates to:
  /// **'Prototype. Watches eye closure while parked or on a trip and raises a check with dispatch.'**
  String get safetyCameraBody;

  /// No description provided for @safetyDispatchWaiting.
  ///
  /// In en, this message translates to:
  /// **'Dispatch is waiting for your acknowledgement. Tap to respond.'**
  String get safetyDispatchWaiting;

  /// No description provided for @historyPdfFailed.
  ///
  /// In en, this message translates to:
  /// **'Could not build the PDF: {error}'**
  String historyPdfFailed(String error);

  /// No description provided for @historyShareTripLink.
  ///
  /// In en, this message translates to:
  /// **'Share trip link'**
  String get historyShareTripLink;

  /// No description provided for @historyTripReportPdfMenu.
  ///
  /// In en, this message translates to:
  /// **'Trip report (PDF)'**
  String get historyTripReportPdfMenu;

  /// No description provided for @historyTripReportPdf.
  ///
  /// In en, this message translates to:
  /// **'Trip report PDF'**
  String get historyTripReportPdf;

  /// No description provided for @playbackSpeedLimit.
  ///
  /// In en, this message translates to:
  /// **'Limit {kmh}'**
  String playbackSpeedLimit(String kmh);

  /// No description provided for @gaQueuedSubmitted.
  ///
  /// In en, this message translates to:
  /// **'Queued offline theft report(s) submitted.'**
  String get gaQueuedSubmitted;

  /// No description provided for @gaMarkedAuthorized.
  ///
  /// In en, this message translates to:
  /// **'Marked as authorized. No further escalation.'**
  String get gaMarkedAuthorized;

  /// No description provided for @gaConfirmFailed.
  ///
  /// In en, this message translates to:
  /// **'Could not confirm. Please try again.'**
  String get gaConfirmFailed;

  /// No description provided for @gaArmingFailed.
  ///
  /// In en, this message translates to:
  /// **'Could not update vehicle arming state.'**
  String get gaArmingFailed;

  /// No description provided for @gaEmergencyContactsTitle.
  ///
  /// In en, this message translates to:
  /// **'Emergency Contacts · {plate}'**
  String gaEmergencyContactsTitle(String plate);

  /// No description provided for @gaNoContacts.
  ///
  /// In en, this message translates to:
  /// **'No emergency contacts added yet.'**
  String get gaNoContacts;

  /// No description provided for @gaIncludeVoiceCall.
  ///
  /// In en, this message translates to:
  /// **'Include automated voice call on escalation'**
  String get gaIncludeVoiceCall;

  /// No description provided for @gaAddContact.
  ///
  /// In en, this message translates to:
  /// **'Add Contact'**
  String get gaAddContact;

  /// No description provided for @gaPrefsTitle.
  ///
  /// In en, this message translates to:
  /// **'Guardian Alert Preferences & Consent'**
  String get gaPrefsTitle;

  /// No description provided for @gaSmsAlerts.
  ///
  /// In en, this message translates to:
  /// **'SMS alerts'**
  String get gaSmsAlerts;

  /// No description provided for @gaWhatsAppAlerts.
  ///
  /// In en, this message translates to:
  /// **'WhatsApp alerts'**
  String get gaWhatsAppAlerts;

  /// No description provided for @gaVoiceConsent.
  ///
  /// In en, this message translates to:
  /// **'Automated security voice call consent'**
  String get gaVoiceConsent;

  /// No description provided for @gaVoiceConsentBody.
  ///
  /// In en, this message translates to:
  /// **'Required to receive automated interactive voice calls on Critical alerts.'**
  String get gaVoiceConsentBody;

  /// No description provided for @gaPrefsSaved.
  ///
  /// In en, this message translates to:
  /// **'Guardian alert preferences saved.'**
  String get gaPrefsSaved;

  /// No description provided for @gaSavePrefs.
  ///
  /// In en, this message translates to:
  /// **'Save Preferences'**
  String get gaSavePrefs;

  /// No description provided for @gaReportStolenTitle.
  ///
  /// In en, this message translates to:
  /// **'Report vehicle stolen?'**
  String get gaReportStolenTitle;

  /// No description provided for @gaReportStolenBody.
  ///
  /// In en, this message translates to:
  /// **'This opens an emergency theft incident for {plate}. The security centre and your emergency contacts will be notified.\n\nContact the police. Do not try to follow or stop the thieves yourself.'**
  String gaReportStolenBody(String plate);

  /// No description provided for @gaReportStolen.
  ///
  /// In en, this message translates to:
  /// **'Report stolen'**
  String get gaReportStolen;

  /// No description provided for @gaTheftOpened.
  ///
  /// In en, this message translates to:
  /// **'Theft incident opened for {plate}.'**
  String gaTheftOpened(String plate);

  /// No description provided for @gaTheftQueuedOffline.
  ///
  /// In en, this message translates to:
  /// **'No network: theft report for {plate} queued offline and will submit automatically.'**
  String gaTheftQueuedOffline(String plate);

  /// No description provided for @gaTitle.
  ///
  /// In en, this message translates to:
  /// **'Guardian AI'**
  String get gaTitle;

  /// No description provided for @gaQueuedCount.
  ///
  /// In en, this message translates to:
  /// **'{count, plural, =1{1 theft report queued offline} other{{count} theft reports queued offline}}'**
  String gaQueuedCount(int count);

  /// No description provided for @gaPullToRetry.
  ///
  /// In en, this message translates to:
  /// **'Pull down to retry submission now.'**
  String get gaPullToRetry;

  /// No description provided for @gaNoActiveAlerts.
  ///
  /// In en, this message translates to:
  /// **'No active security alerts.'**
  String get gaNoActiveAlerts;

  /// No description provided for @gaAlertPlateRisk.
  ///
  /// In en, this message translates to:
  /// **'{plate} · Risk {score}/100'**
  String gaAlertPlateRisk(String plate, Object score);

  /// No description provided for @gaThisWasMe.
  ///
  /// In en, this message translates to:
  /// **'This was me'**
  String get gaThisWasMe;

  /// No description provided for @gaContacts.
  ///
  /// In en, this message translates to:
  /// **'Contacts'**
  String get gaContacts;

  /// No description provided for @gaReportStolenButton.
  ///
  /// In en, this message translates to:
  /// **'REPORT VEHICLE STOLEN'**
  String get gaReportStolenButton;

  /// No description provided for @drvAvgScore.
  ///
  /// In en, this message translates to:
  /// **'Avg score'**
  String get drvAvgScore;

  /// No description provided for @drvNoScore.
  ///
  /// In en, this message translates to:
  /// **'No score'**
  String get drvNoScore;

  /// No description provided for @drvSuspendedAssigned.
  ///
  /// In en, this message translates to:
  /// **'{p0} is suspended but still assigned to {p1}'**
  String drvSuspendedAssigned(Object p0, Object p1);

  /// No description provided for @drvReassignHint.
  ///
  /// In en, this message translates to:
  /// **'Reassign the vehicle to an active driver'**
  String get drvReassignHint;

  /// No description provided for @drvLicencesExpired.
  ///
  /// In en, this message translates to:
  /// **'{p0} licences expired'**
  String drvLicencesExpired(Object p0);

  /// No description provided for @drvLicencesExpiring.
  ///
  /// In en, this message translates to:
  /// **'{p0} licences expiring soon'**
  String drvLicencesExpiring(Object p0);

  /// No description provided for @drvPendingVerification.
  ///
  /// In en, this message translates to:
  /// **'{p0} awaiting verification'**
  String drvPendingVerification(Object p0);

  /// No description provided for @drvTopDriver.
  ///
  /// In en, this message translates to:
  /// **'Top driver: {p0}'**
  String drvTopDriver(Object p0);

  /// No description provided for @drvNoVehicle.
  ///
  /// In en, this message translates to:
  /// **'No vehicle'**
  String get drvNoVehicle;

  /// No description provided for @drvGpsOffline.
  ///
  /// In en, this message translates to:
  /// **'GPS offline'**
  String get drvGpsOffline;

  /// No description provided for @drvTotalDrivers.
  ///
  /// In en, this message translates to:
  /// **'Total drivers'**
  String get drvTotalDrivers;

  /// No description provided for @drvViolations.
  ///
  /// In en, this message translates to:
  /// **'Open violations'**
  String get drvViolations;

  /// No description provided for @alAcknowledged.
  ///
  /// In en, this message translates to:
  /// **'Acknowledged'**
  String get alAcknowledged;

  /// No description provided for @ratingExcellent.
  ///
  /// In en, this message translates to:
  /// **'Excellent'**
  String get ratingExcellent;

  /// No description provided for @ratingFair.
  ///
  /// In en, this message translates to:
  /// **'Fair'**
  String get ratingFair;

  /// No description provided for @ratingPoor.
  ///
  /// In en, this message translates to:
  /// **'Poor'**
  String get ratingPoor;

  /// No description provided for @drivingAnomalies.
  ///
  /// In en, this message translates to:
  /// **'Driving anomalies'**
  String get drivingAnomalies;

  /// No description provided for @anomalySpeedDrop.
  ///
  /// In en, this message translates to:
  /// **'Sudden speed drop'**
  String get anomalySpeedDrop;

  /// No description provided for @anomalyOffRoute.
  ///
  /// In en, this message translates to:
  /// **'Off route'**
  String get anomalyOffRoute;

  /// No description provided for @anomalyNightArea.
  ///
  /// In en, this message translates to:
  /// **'Night driving in a new area'**
  String get anomalyNightArea;

  /// No description provided for @anomalyOther.
  ///
  /// In en, this message translates to:
  /// **'Unusual driving'**
  String get anomalyOther;

  /// No description provided for @anomaliesToReview.
  ///
  /// In en, this message translates to:
  /// **'To review'**
  String get anomaliesToReview;

  /// No description provided for @markReviewed.
  ///
  /// In en, this message translates to:
  /// **'Mark as reviewed'**
  String get markReviewed;

  /// No description provided for @reviewed.
  ///
  /// In en, this message translates to:
  /// **'Reviewed'**
  String get reviewed;

  /// No description provided for @noAnomalies.
  ///
  /// In en, this message translates to:
  /// **'No driving anomalies'**
  String get noAnomalies;

  /// No description provided for @noAnomaliesHint.
  ///
  /// In en, this message translates to:
  /// **'Sudden speed drops, off-route driving and unusual night trips show up here.'**
  String get noAnomaliesHint;

  /// No description provided for @sosAlertsTitle.
  ///
  /// In en, this message translates to:
  /// **'SOS alerts'**
  String get sosAlertsTitle;

  /// No description provided for @sosNeedsHelp.
  ///
  /// In en, this message translates to:
  /// **'Needs help'**
  String get sosNeedsHelp;

  /// No description provided for @noOpenSos.
  ///
  /// In en, this message translates to:
  /// **'No open SOS'**
  String get noOpenSos;

  /// No description provided for @noOpenSosHint.
  ///
  /// In en, this message translates to:
  /// **'When a driver presses SOS, it shows here.'**
  String get noOpenSosHint;

  /// No description provided for @noResolvedSos.
  ///
  /// In en, this message translates to:
  /// **'No resolved SOS yet'**
  String get noResolvedSos;

  /// No description provided for @sosFromTrackers.
  ///
  /// In en, this message translates to:
  /// **'SOS button on trackers'**
  String get sosFromTrackers;

  /// No description provided for @sosResponder.
  ///
  /// In en, this message translates to:
  /// **'Responder: {p0}'**
  String sosResponder(Object p0);

  /// No description provided for @sosNoLocation.
  ///
  /// In en, this message translates to:
  /// **'No location was sent'**
  String get sosNoLocation;

  /// No description provided for @sosResolveConfirm.
  ///
  /// In en, this message translates to:
  /// **'Resolve this SOS only when the driver is safe.'**
  String get sosResolveConfirm;

  /// No description provided for @sosMarkedResolved.
  ///
  /// In en, this message translates to:
  /// **'SOS resolved'**
  String get sosMarkedResolved;

  /// No description provided for @clientLinkTitle.
  ///
  /// In en, this message translates to:
  /// **'Customer tracking link'**
  String get clientLinkTitle;

  /// No description provided for @clientLinkHint.
  ///
  /// In en, this message translates to:
  /// **'The customer can follow this trip live without signing in.'**
  String get clientLinkHint;

  /// No description provided for @clientLinkValidFor.
  ///
  /// In en, this message translates to:
  /// **'Valid for'**
  String get clientLinkValidFor;

  /// No description provided for @clientLinkHours.
  ///
  /// In en, this message translates to:
  /// **'{p0} hours'**
  String clientLinkHours(Object p0);

  /// No description provided for @clientLinkCreate.
  ///
  /// In en, this message translates to:
  /// **'Create link'**
  String get clientLinkCreate;

  /// No description provided for @clientLinkCreateNew.
  ///
  /// In en, this message translates to:
  /// **'Create a new link'**
  String get clientLinkCreateNew;

  /// No description provided for @clientLinkReplaces.
  ///
  /// In en, this message translates to:
  /// **'A new link stops the old one.'**
  String get clientLinkReplaces;

  /// No description provided for @clientLinkCopy.
  ///
  /// In en, this message translates to:
  /// **'Copy'**
  String get clientLinkCopy;

  /// No description provided for @clientLinkShare.
  ///
  /// In en, this message translates to:
  /// **'Share'**
  String get clientLinkShare;

  /// No description provided for @clientLinkCopied.
  ///
  /// In en, this message translates to:
  /// **'Link copied'**
  String get clientLinkCopied;

  /// No description provided for @clientLinkStop.
  ///
  /// In en, this message translates to:
  /// **'Stop link'**
  String get clientLinkStop;

  /// No description provided for @clientLinkStopConfirm.
  ///
  /// In en, this message translates to:
  /// **'The customer will no longer be able to open this link.'**
  String get clientLinkStopConfirm;

  /// No description provided for @clientLinkStopped.
  ///
  /// In en, this message translates to:
  /// **'Link stopped'**
  String get clientLinkStopped;

  /// No description provided for @clientLinkCannotShow.
  ///
  /// In en, this message translates to:
  /// **'This link can\'t be shown again. Create a new one.'**
  String get clientLinkCannotShow;

  /// No description provided for @clientLinkShareText.
  ///
  /// In en, this message translates to:
  /// **'Track your trip live: {p0}'**
  String clientLinkShareText(Object p0);

  /// No description provided for @mediaAccessOff.
  ///
  /// In en, this message translates to:
  /// **'Camera or photo access is off for this app. Turn it on in Settings.'**
  String get mediaAccessOff;

  /// No description provided for @receiptPhoto.
  ///
  /// In en, this message translates to:
  /// **'Receipt photo'**
  String get receiptPhoto;

  /// No description provided for @cannotLoadImage.
  ///
  /// In en, this message translates to:
  /// **'Couldn\'t load the image'**
  String get cannotLoadImage;

  /// No description provided for @couldNotOpenMaps.
  ///
  /// In en, this message translates to:
  /// **'Couldn\'t open the map'**
  String get couldNotOpenMaps;
}

class _AppLocalizationsDelegate
    extends LocalizationsDelegate<AppLocalizations> {
  const _AppLocalizationsDelegate();

  @override
  Future<AppLocalizations> load(Locale locale) {
    return SynchronousFuture<AppLocalizations>(lookupAppLocalizations(locale));
  }

  @override
  bool isSupported(Locale locale) =>
      <String>['ar', 'en', 'ur'].contains(locale.languageCode);

  @override
  bool shouldReload(_AppLocalizationsDelegate old) => false;
}

AppLocalizations lookupAppLocalizations(Locale locale) {
  // Lookup logic when only language code is specified.
  switch (locale.languageCode) {
    case 'ar':
      return AppLocalizationsAr();
    case 'en':
      return AppLocalizationsEn();
    case 'ur':
      return AppLocalizationsUr();
  }

  throw FlutterError(
      'AppLocalizations.delegate failed to load unsupported locale "$locale". This is likely '
      'an issue with the localizations generation tool. Please file an issue '
      'on GitHub with a reproducible sample app and the gen-l10n configuration '
      'that was used.');
}
