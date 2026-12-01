plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.android")
    // The Flutter Gradle Plugin must be applied after the Android and Kotlin Gradle plugins.
    id("dev.flutter.flutter-gradle-plugin")
}

import java.util.Properties
import java.io.FileInputStream

// Apply Google Services only when google-services.json is present (gitignored).
// Without it Firebase.initializeApp() fails at runtime and push cannot get an FCM token.
val googleServicesJson = file("google-services.json")
if (googleServicesJson.exists()) {
    apply(plugin = "com.google.gms.google-services")
} else {
    logger.warn(
        "WARNING: android/app/google-services.json missing — Firebase/FCM disabled. " +
            "Copy the Firebase Android config into android/app/google-services.json for push.",
    )
}

val keystoreProperties = Properties()
val keystorePropertiesFile = rootProject.file("key.properties")
val hasReleaseKeystore = keystorePropertiesFile.exists()
if (hasReleaseKeystore) {
    keystoreProperties.load(FileInputStream(keystorePropertiesFile))
}

android {
    namespace = "com.sheikhgo.fleet"
    // Explicit, not flutter.*: a Flutter upgrade must not silently change
    // background-location / foreground-service rules (targetSdk).
    compileSdk = 36
    ndkVersion = flutter.ndkVersion

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    defaultConfig {
        applicationId = "com.sheikhgo.fleet"
        minSdk = 24
        targetSdk = 36
        versionCode = flutter.versionCode
        versionName = flutter.versionName

        val localProperties = Properties()
        val localPropertiesFile = rootProject.file("local.properties")
        if (localPropertiesFile.exists()) {
            localPropertiesFile.inputStream().use { localProperties.load(it) }
        }
        val mapsProperties = Properties()
        val mapsPropertiesFile = rootProject.file("maps.properties")
        if (mapsPropertiesFile.exists()) {
            mapsPropertiesFile.inputStream().use { mapsProperties.load(it) }
        }
        val mapsKey = localProperties.getProperty("GOOGLE_MAPS_API_KEY")
            ?: mapsProperties.getProperty("GOOGLE_MAPS_API_KEY")
            ?: (project.findProperty("GOOGLE_MAPS_API_KEY") as String?)
            ?: System.getenv("GOOGLE_MAPS_API_KEY")
            ?: ""
        manifestPlaceholders["GOOGLE_MAPS_API_KEY"] = mapsKey
    }

    signingConfigs {
        if (hasReleaseKeystore) {
            create("release") {
                keyAlias = keystoreProperties["keyAlias"] as String
                keyPassword = keystoreProperties["keyPassword"] as String
                storeFile = file(keystoreProperties["storeFile"] as String)
                storePassword = keystoreProperties["storePassword"] as String
            }
        }
    }

    buildTypes {
        // Maps SDK Android keys are restricted by package + signing SHA-1.
        // Prefer the upload keystore for debug when present so emulator/device
        // builds match the SHA-1 allowlisted on SheikhGo-Android (debug-only
        // cert often missing after Play/upload fingerprints are added).
        debug {
            if (hasReleaseKeystore) {
                signingConfig = signingConfigs.getByName("release")
            }
        }
        release {
            signingConfig = if (hasReleaseKeystore) {
                signingConfigs.getByName("release")
            } else if (project.hasProperty("allowDebugSignedRelease")) {
                logger.warn(
                    "WARNING: signing the release with the DEBUG key (-PallowDebugSignedRelease). " +
                        "For local smoke builds only — Play Console will reject this AAB.",
                )
                signingConfigs.getByName("debug")
            } else {
                // Fail loudly instead of silently shipping a debug-signed release.
                throw GradleException(
                    "android/key.properties not found — refusing to sign a release build with the DEBUG key. " +
                        "Copy key.properties.example → key.properties and point storeFile at your upload .jks, " +
                        "or pass -PallowDebugSignedRelease for a local smoke build only.",
                )
            }
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(
                getDefaultProguardFile("proguard-android-optimize.txt"),
                "proguard-rules.pro",
            )
        }
    }
}

kotlin {
    compilerOptions {
        jvmTarget = org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_17
    }
}

flutter {
    source = "../.."
}
