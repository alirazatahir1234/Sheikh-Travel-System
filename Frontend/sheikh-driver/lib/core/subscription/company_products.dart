/// The notice for a company that bought TravelNexus or Cargo without GPS &
/// Fleet. Everything else in this app is a fleet screen the API refuses it.
const noGpsRoute = '/no-gps';

/// Where a signed-in user of a company without GPS & Fleet is sent, or null
/// when the current page may stay. Pure, so the rule is testable on its own.
String? noGpsRedirect({
  required bool isWithoutFleet,
  required bool isLoggedIn,
  required String location,
}) {
  if (!isLoggedIn) return null;
  if (isWithoutFleet) return location == noGpsRoute ? null : noGpsRoute;
  // The company has GPS & Fleet (again): leave the notice.
  return location == noGpsRoute ? '/dashboard' : null;
}
