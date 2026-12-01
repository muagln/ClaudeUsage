package com.claudeusage.statusbar

import android.Manifest
import android.annotation.SuppressLint
import android.app.Activity
import android.content.Intent
import android.content.SharedPreferences
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.PowerManager
import android.provider.Settings
import android.widget.ArrayAdapter
import android.widget.Button
import android.widget.EditText
import android.widget.RadioGroup
import android.widget.Spinner
import android.widget.TextView
import android.widget.Toast

class MainActivity : Activity() {

    private val intervals = intArrayOf(1, 2, 5, 10, 15, 30, 60)

    private lateinit var token: EditText
    private lateinit var interval: Spinner
    private lateinit var mode: RadioGroup
    private lateinit var status: TextView

    private val listener = SharedPreferences.OnSharedPreferenceChangeListener { _, key ->
        if (key == Prefs.KEY_STATUS) showStatus()
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_main)

        token = findViewById(R.id.token)
        interval = findViewById(R.id.interval)
        mode = findViewById(R.id.iconMode)
        status = findViewById(R.id.status)

        interval.adapter = ArrayAdapter(
            this, android.R.layout.simple_spinner_dropdown_item,
            intervals.map { if (it == 1) "jede Minute" else "alle $it Minuten" }
        )
        token.setText(Prefs.token(this))
        interval.setSelection(intervals.indexOf(Prefs.intervalMin(this)).coerceAtLeast(0))
        mode.check(
            when (Prefs.iconMode(this)) {
                Prefs.MODE_WEEK -> R.id.modeWeek
                Prefs.MODE_BOTH -> R.id.modeBoth
                else -> R.id.modeSession
            }
        )

        findViewById<Button>(R.id.start).setOnClickListener { saveAndStart() }
        findViewById<Button>(R.id.stop).setOnClickListener {
            UsageService.send(this, UsageService.ACTION_STOP)
            Prefs.setStatus(this, "Gestoppt")
        }
        findViewById<Button>(R.id.battery).setOnClickListener { askBatteryExemption() }
    }

    override fun onResume() {
        super.onResume()
        Prefs.get(this).registerOnSharedPreferenceChangeListener(listener)
        showStatus()
    }

    override fun onPause() {
        Prefs.get(this).unregisterOnSharedPreferenceChangeListener(listener)
        super.onPause()
    }

    private fun showStatus() {
        status.text = Prefs.status(this)
    }

    private fun saveAndStart() {
        val t = token.text.toString().trim()
        if (t.isEmpty()) {
            Toast.makeText(this, "Bitte zuerst einen Schlüssel eintragen", Toast.LENGTH_SHORT).show()
            return
        }
        val m = when (mode.checkedRadioButtonId) {
            R.id.modeWeek -> Prefs.MODE_WEEK
            R.id.modeBoth -> Prefs.MODE_BOTH
            else -> Prefs.MODE_SESSION
        }
        Prefs.save(this, t, intervals[interval.selectedItemPosition], m)

        if (Build.VERSION.SDK_INT >= 33 &&
            checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED
        ) {
            requestPermissions(arrayOf(Manifest.permission.POST_NOTIFICATIONS), 1)
        } else {
            start()
        }
    }

    override fun onRequestPermissionsResult(requestCode: Int, permissions: Array<out String>, grantResults: IntArray) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults)
        if (grantResults.firstOrNull() != PackageManager.PERMISSION_GRANTED) {
            Toast.makeText(
                this, "Ohne Benachrichtigungs-Berechtigung kann nichts in der Statusleiste erscheinen",
                Toast.LENGTH_LONG
            ).show()
        }
        start()
    }

    private fun start() {
        UsageService.send(this, UsageService.ACTION_START)
        Toast.makeText(this, "Gestartet", Toast.LENGTH_SHORT).show()
    }

    @SuppressLint("BatteryLife")
    private fun askBatteryExemption() {
        val pm = getSystemService(PowerManager::class.java)
        if (pm.isIgnoringBatteryOptimizations(packageName)) {
            Toast.makeText(this, "Bereits ausgenommen", Toast.LENGTH_SHORT).show()
            return
        }
        startActivity(
            Intent(Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, Uri.parse("package:$packageName"))
        )
    }
}
