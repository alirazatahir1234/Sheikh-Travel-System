package com.sheikhgo.fleet

import android.app.NotificationChannel
import android.app.NotificationManager
import android.os.Build
import android.os.Bundle
import android.view.WindowManager
import io.flutter.embedding.android.FlutterFragmentActivity
import io.flutter.embedding.engine.FlutterEngine
import io.flutter.plugin.common.MethodChannel

/// [FlutterFragmentActivity] is required by local_auth (BiometricPrompt).
class MainActivity : FlutterFragmentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        ensureDefaultPushChannel()
        super.onCreate(savedInstanceState)
    }

    /** FLAG_SECURE for payment / driver-document screens (Dart SecureScreen). */
    override fun configureFlutterEngine(flutterEngine: FlutterEngine) {
        super.configureFlutterEngine(flutterEngine)
        MethodChannel(flutterEngine.dartExecutor.binaryMessenger, "sheikhgo/secure_screen")
            .setMethodCallHandler { call, result ->
                if (call.method != "setSecure") {
                    result.notImplemented()
                    return@setMethodCallHandler
                }
                val secure = call.arguments as? Boolean ?: false
                runOnUiThread {
                    if (secure) {
                        window.addFlags(WindowManager.LayoutParams.FLAG_SECURE)
                    } else {
                        window.clearFlags(WindowManager.LayoutParams.FLAG_SECURE)
                    }
                    result.success(null)
                }
            }
    }

    /** Android 8+ channel referenced by FCM default_notification_channel_id. */
    private fun ensureDefaultPushChannel() {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.O) return
        val manager = getSystemService(NotificationManager::class.java) ?: return
        val id = "sheikhgo_default"
        if (manager.getNotificationChannel(id) != null) return
        val channel = NotificationChannel(
            id,
            "SheikhGo Alerts",
            NotificationManager.IMPORTANCE_HIGH,
        ).apply {
            description = "Fleet alerts, trips, and GPS command updates"
            enableVibration(true)
        }
        manager.createNotificationChannel(channel)
    }
}
