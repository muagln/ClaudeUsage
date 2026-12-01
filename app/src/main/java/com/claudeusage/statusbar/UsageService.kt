package com.claudeusage.statusbar

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.ServiceInfo
import android.graphics.drawable.Icon
import android.os.Build
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import java.time.Duration
import java.time.Instant
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.util.Locale
import java.util.concurrent.Executors
import kotlin.math.roundToInt

class UsageService : Service() {

    companion object {
        const val ACTION_START = "start"
        const val ACTION_REFRESH = "refresh"
        const val ACTION_STOP = "stop"
        private const val CHANNEL_ID = "usage"
        private const val NOTIF_ID = 1

        fun send(ctx: Context, action: String) {
            val i = Intent(ctx, UsageService::class.java).setAction(action)
            if (action == ACTION_STOP) ctx.startService(i) else ctx.startForegroundService(i)
        }
    }

    private val handler = Handler(Looper.getMainLooper())
    private val executor = Executors.newSingleThreadExecutor()
    private var running = false
    private var fetching = false
    private var usage: Usage? = null
    private var error: String? = null
    private var lastAttempt = Instant.EPOCH

    private val fetchTick = object : Runnable {
        override fun run() {
            refresh()
            handler.postDelayed(this, Prefs.intervalMin(this@UsageService) * 60_000L)
        }
    }

    // keeps the "reset in …" countdown current between fetches
    private val minuteTick = object : Runnable {
        override fun run() {
            updateNotification()
            handler.postDelayed(this, 60_000L)
        }
    }

    // Handler delays stall while the phone sleeps (Doze); catch up when the screen turns on
    private val screenOn = object : BroadcastReceiver() {
        override fun onReceive(c: Context, i: Intent) {
            if (Duration.between(lastAttempt, Instant.now()).toMinutes() >= 1) refresh()
            updateNotification()
        }
    }

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onCreate() {
        super.onCreate()
        val ch = NotificationChannel(CHANNEL_ID, "Claude-Nutzung", NotificationManager.IMPORTANCE_LOW).apply {
            description = "Dauerhafte Anzeige der Claude-Nutzung in der Statusleiste"
            setShowBadge(false)
        }
        getSystemService(NotificationManager::class.java).createNotificationChannel(ch)
        registerReceiver(screenOn, IntentFilter(Intent.ACTION_SCREEN_ON))
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == ACTION_STOP) {
            Prefs.setEnabled(this, false)
            stopForeground(STOP_FOREGROUND_REMOVE)
            stopSelf()
            return START_NOT_STICKY
        }
        Prefs.setEnabled(this, true)
        val n = buildNotification()
        if (Build.VERSION.SDK_INT >= 34) {
            startForeground(NOTIF_ID, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE)
        } else {
            startForeground(NOTIF_ID, n)
        }
        if (!running) {
            running = true
            handler.post(fetchTick)
            handler.postDelayed(minuteTick, 60_000L)
        } else {
            // settings changed or manual refresh: fetch now and restart the interval
            handler.removeCallbacks(fetchTick)
            handler.post(fetchTick)
        }
        return START_STICKY
    }

    override fun onDestroy() {
        handler.removeCallbacksAndMessages(null)
        runCatching { unregisterReceiver(screenOn) }
        executor.shutdownNow()
        super.onDestroy()
    }

    private fun refresh() {
        if (fetching) return
        fetching = true
        lastAttempt = Instant.now()
        val token = Prefs.token(this)
        executor.execute {
            val result = runCatching { UsageClient.fetch(this, token) }
            handler.post {
                fetching = false
                result.onSuccess { usage = it; error = null }
                    .onFailure { error = it.message ?: it.javaClass.simpleName }
                updateNotification()
            }
        }
    }

    private fun updateNotification() {
        if (!running) return
        getSystemService(NotificationManager::class.java).notify(NOTIF_ID, buildNotification())
    }

    private fun pct(w: UsageWindow?): String {
        if (w == null) return "–"
        // a window whose reset time has passed is empty again
        if (w.resetsAt != null && w.resetsAt.isBefore(Instant.now())) return "0"
        return w.percent.coerceIn(0.0, 999.0).roundToInt().toString()
    }

    private fun icon(): Icon {
        val u = usage
        if (u == null) return IconRenderer.single(if (error != null) "!" else "…")
        return when (Prefs.iconMode(this)) {
            Prefs.MODE_WEEK -> IconRenderer.single(pct(u.week))
            Prefs.MODE_BOTH -> IconRenderer.double(pct(u.session), pct(u.week))
            else -> IconRenderer.single(pct(u.session))
        }
    }

    private fun untilText(t: Instant?): String {
        if (t == null) return ""
        val d = Duration.between(Instant.now(), t)
        if (d.isNegative) return " · zurückgesetzt"
        val h = d.toHours()
        val m = d.toMinutes() % 60
        return if (h >= 24) {
            val fmt = DateTimeFormatter.ofPattern("EE HH:mm", Locale.GERMAN).withZone(ZoneId.systemDefault())
            " · Reset ${fmt.format(t)}"
        } else " · Reset in ${h} h ${m} min"
    }

    private fun buildNotification(): Notification {
        val u = usage
        val title: String
        val text: String
        if (u == null) {
            title = if (error != null) "Claude: Fehler" else "Claude: wird geladen…"
            text = error ?: ""
        } else {
            title = "Claude · Session ${pct(u.session)} % · Woche ${pct(u.week)} %"
            val lines = mutableListOf(
                "5 h: ${pct(u.session)} %${untilText(u.session?.resetsAt)}",
                "Woche: ${pct(u.week)} %${untilText(u.week?.resetsAt)}",
            )
            u.weekOpus?.let { lines += "Woche Opus: ${pct(it)} %${untilText(it.resetsAt)}" }
            val time = DateTimeFormatter.ofPattern("HH:mm").withZone(ZoneId.systemDefault()).format(u.fetchedAt)
            lines += if (error != null) "Stand $time · letzter Abruf fehlgeschlagen: $error" else "Stand $time"
            text = lines.joinToString("\n")
        }
        Prefs.setStatus(this, if (text.isEmpty()) title else "$title\n$text")

        val open = PendingIntent.getActivity(
            this, 0, Intent(this, MainActivity::class.java),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        )
        val refresh = PendingIntent.getService(
            this, 1, Intent(this, UsageService::class.java).setAction(ACTION_REFRESH),
            PendingIntent.FLAG_IMMUTABLE or PendingIntent.FLAG_UPDATE_CURRENT
        )
        return Notification.Builder(this, CHANNEL_ID)
            .setSmallIcon(icon())
            .setContentTitle(title)
            .setContentText(text.lineSequence().firstOrNull().orEmpty())
            .setStyle(Notification.BigTextStyle().bigText(text))
            .setContentIntent(open)
            .addAction(Notification.Action.Builder(null as Icon?, "Aktualisieren", refresh).build())
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .setShowWhen(false)
            .setCategory(Notification.CATEGORY_STATUS)
            .setVisibility(Notification.VISIBILITY_PUBLIC)
            .apply {
                if (Build.VERSION.SDK_INT >= 31) setForegroundServiceBehavior(Notification.FOREGROUND_SERVICE_IMMEDIATE)
            }
            .build()
    }
}
