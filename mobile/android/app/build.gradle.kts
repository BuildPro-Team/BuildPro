import java.util.Properties

plugins {
    id("com.android.application")
    // The Flutter Gradle Plugin must be applied after the Android and Kotlin Gradle plugins.
    id("dev.flutter.flutter-gradle-plugin")
}

val releaseKeystoreFile = rootProject.file("key.properties")
val releaseKeystoreProperties = Properties()
if (releaseKeystoreFile.isFile) {
    releaseKeystoreFile.inputStream().use { releaseKeystoreProperties.load(it) }
}

android {
    namespace = "com.buildpro.buildpro_mobile"
    compileSdk = flutter.compileSdkVersion
    ndkVersion = flutter.ndkVersion

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    defaultConfig {
        // TODO: Specify your own unique Application ID (https://developer.android.com/studio/build/application-id.html).
        applicationId = "com.buildpro.buildpro_mobile"
        // You can update the following values to match your application needs.
        // For more information, see: https://flutter.dev/to/review-gradle-config.
        minSdk = flutter.minSdkVersion
        targetSdk = flutter.targetSdkVersion
        // Uses the version code from pubspec.yaml. When using split APKs, 1000 * ABI_VERSION
        // is added automatically by Flutter. (https://developer.android.com/studio/build/configure-apk-splits#configure-APK-versions)
        // You can force using the value of versionCode by specifying the `-P force-version-code-ignoring-abi=true`
        // flag during build.
        versionCode = flutter.versionCode
        versionName = flutter.versionName
    }

    signingConfigs {
        if (releaseKeystoreFile.isFile) {
            val requiredProperties = listOf("storeFile", "storePassword", "keyAlias", "keyPassword")
            require(requiredProperties.all { !releaseKeystoreProperties.getProperty(it).isNullOrBlank() }) {
                "Android release signing configuration is incomplete."
            }
            val releaseStore = rootProject.file(releaseKeystoreProperties.getProperty("storeFile"))
            val releaseAlias = releaseKeystoreProperties.getProperty("keyAlias")
            require(releaseStore.isFile && !releaseStore.name.equals("debug.keystore", ignoreCase = true)
                && !releaseAlias.equals("androiddebugkey", ignoreCase = true)) {
                "Use a dedicated Android release keystore."
            }
            create("release") {
                storeFile = releaseStore
                storePassword = releaseKeystoreProperties.getProperty("storePassword")
                keyAlias = releaseAlias
                keyPassword = releaseKeystoreProperties.getProperty("keyPassword")
            }
        }
    }

    buildTypes {
        release {
            // Without owner-provided release signing, Gradle produces an unsigned artifact.
            signingConfig = signingConfigs.findByName("release")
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
