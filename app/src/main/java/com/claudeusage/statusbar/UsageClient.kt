package com.claudeusage.statusbar

import android.content.Context
import org.json.JSONArray
import org.json.JSONObject
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import java.time.Instant
import java.time.OffsetDateTime

data class UsageWindow(val percent: Double, val resetsAt: Instant?)

data class Usage(
    val session: UsageWindow?,   // 5-hour limit
    val week: UsageWindow?,      // 7-day limit (all models)
    val weekOpus: UsageWindow?,  // 7-day limit for Opus, if the plan has one
    val fetchedAt: Instant,
)

class AuthException(msg: String) : IOException(msg)

/**
 * Reads the usage limits that claude.ai shows under Settings > Usage
 * (and Claude Code under /usage).
 *
 * - sk-ant-oat… (Claude Code OAuth token): api.anthropic.com/api/oauth/usage
 * - anything else is treated as the claude.ai "sessionKey" cookie:
 *   claude.ai/api/organizations/{org}/usage
 *
 * Both endpoints are the ones the official clients use; they are not part of
 * the documented public API and may change.
 */
object UsageClient {
    private const val UA =
        "Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Mobile Safari/537.36"

    fun fetch(ctx: Context, token: String): Usage {
        if (token.isBlank()) throw AuthException("Kein Zugangsschlüssel eingetragen")
        val json = if (token.startsWith("sk-ant-oat")) fetchOAuth(token) else fetchWeb(ctx, token)
        return parse(json)
    }

    private fun fetchOAuth(token: String): JSONObject = JSONObject(
        get(
            "https://api.anthropic.com/api/oauth/usage",
            mapOf(
                "Authorization" to "Bearer $token",
                "anthropic-beta" to "oauth-2025-04-20",
                "Accept" to "application/json",
            )
        )
    )

    private fun fetchWeb(ctx: Context, sessionKey: String): JSONObject {
        val headers = mapOf(
            "Cookie" to "sessionKey=$sessionKey",
            "User-Agent" to UA,
            "Accept" to "application/json",
            "Referer" to "https://claude.ai/settings/usage",
        )
        val org = Prefs.orgId(ctx) ?: findOrg(headers).also { Prefs.setOrgId(ctx, it) }
        return try {
            JSONObject(get("https://claude.ai/api/organizations/$org/usage", headers))
        } catch (e: IOException) {
            Prefs.setOrgId(ctx, null) // look it up again next time
            throw e
        }
    }

    private fun findOrg(headers: Map<String, String>): String {
        val orgs = JSONArray(get("https://claude.ai/api/organizations", headers))
        var fallback: String? = null
        for (i in 0 until orgs.length()) {
            val o = orgs.getJSONObject(i)
            val uuid = o.optString("uuid")
            if (uuid.isEmpty()) continue
            if (fallback == null) fallback = uuid
            val caps = o.optJSONArray("capabilities") ?: continue
            for (j in 0 until caps.length()) if (caps.optString(j) == "chat") return uuid
        }
        return fallback ?: throw IOException("Keine Organisation im claude.ai-Konto gefunden")
    }

    private fun get(url: String, headers: Map<String, String>): String {
        val c = URL(url).openConnection() as HttpURLConnection
        try {
            c.connectTimeout = 15_000
            c.readTimeout = 15_000
            headers.forEach { (k, v) -> c.setRequestProperty(k, v) }
            val code = c.responseCode
            if (code in 200..299) return c.inputStream.bufferedReader().use { it.readText() }
            val body = c.errorStream?.bufferedReader()?.use { it.readText() }.orEmpty()
            when (code) {
                401 -> throw AuthException("Schlüssel ungültig oder abgelaufen (HTTP 401)")
                403 -> throw AuthException(
                    if (body.contains("cloudflare", true) || body.contains("<html", true))
                        "claude.ai blockiert die Anfrage (HTTP 403, Cloudflare)"
                    else "Zugriff verweigert (HTTP 403)"
                )
                else -> throw IOException("HTTP $code: ${body.take(200)}")
            }
        } finally {
            c.disconnect()
        }
    }

    fun parse(o: JSONObject) = Usage(
        session = window(o, "five_hour"),
        week = window(o, "seven_day"),
        weekOpus = window(o, "seven_day_opus"),
        fetchedAt = Instant.now(),
    )

    private fun window(o: JSONObject, key: String): UsageWindow? {
        val w = o.optJSONObject(key) ?: return null
        if (!w.has("utilization") || w.isNull("utilization")) return null
        val reset = if (w.isNull("resets_at")) null else
            runCatching { OffsetDateTime.parse(w.getString("resets_at")).toInstant() }.getOrNull()
        return UsageWindow(w.getDouble("utilization"), reset)
    }
}
