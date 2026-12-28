# Noxium for Android keeps code shrinking disabled for now; these rules are here for when it is
# enabled: the persisted models are (de)serialized by Gson via reflection.
-keep class com.noxium.browser.data.** { *; }
-keepattributes Signature
-keepattributes *Annotation*
