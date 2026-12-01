package com.claudeusage.statusbar

import android.content.Context
import android.content.SharedPreferences

object Prefs {
    const val MODE_SESSION = 0
    const val MODE_WEEK = 1
    const val MODE_BOTH = 2

    const val KEY_STATUS = "status"

    fun get(ctx: Context): SharedPreferences =
        ctx.getSharedPreferences("settings", Context.MODE_PRIVATE)

    fun token(ctx: Context) = get(ctx).getString("token", "")!!.trim()
    fun intervalMin(ctx: Context) = get(ctx).getInt("interval", 5)
    fun iconMode(ctx: Context) = get(ctx).getInt("iconMode", MODE_SESSION)
    fun enabled(ctx: Context) = get(ctx).getBoolean("enabled", false)
    fun orgId(ctx: Context): String? = get(ctx).getString("orgId", null)
    fun status(ctx: Context) = get(ctx).getString(KEY_STATUS, "")!!

    fun setOrgId(ctx: Context, id: String?) = get(ctx).edit().putString("orgId", id).apply()
    fun setEnabled(ctx: Context, v: Boolean) = get(ctx).edit().putBoolean("enabled", v).apply()
    fun setStatus(ctx: Context, s: String) = get(ctx).edit().putString(KEY_STATUS, s).apply()

    fun save(ctx: Context, token: String, interval: Int, mode: Int) {
        val changed = token(ctx) != token.trim()
        val e = get(ctx).edit()
            .putString("token", token.trim())
            .putInt("interval", interval)
            .putInt("iconMode", mode)
        // other account => organization must be looked up again
        if (changed) e.remove("orgId")
        e.apply()
    }
}
