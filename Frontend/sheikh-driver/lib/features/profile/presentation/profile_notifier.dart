import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../data/profile_api.dart';
import '../domain/driver_profile_model.dart';
import '../../auth/data/session_scope.dart';

final profileProvider =
    AsyncNotifierProvider.autoDispose<ProfileNotifier, DriverProfile>(
        ProfileNotifier.new);

class ProfileNotifier extends AutoDisposeAsyncNotifier<DriverProfile> {
  @override
  Future<DriverProfile> build() {
    if (ref.keepAliveForSession() == null) {
      return Future.error(StateError('Not signed in'));
    }
    return ref.read(profileApiProvider).getProfile();
  }

  Future<void> refresh() async {
    state = const AsyncLoading();
    state =
        await AsyncValue.guard(() => ref.read(profileApiProvider).getProfile());
  }
}
