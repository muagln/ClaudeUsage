package com.claudeusage.statusbar

import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Paint
import android.graphics.Typeface
import android.graphics.drawable.Icon

/**
 * Draws text into a bitmap that is used as the notification's small icon.
 * The status bar only uses the alpha channel, so plain white is enough.
 */
object IconRenderer {
    private const val SIZE = 128

    private fun paint() = Paint(Paint.ANTI_ALIAS_FLAG).apply {
        color = Color.WHITE
        textAlign = Paint.Align.CENTER
        typeface = Typeface.create("sans-serif-condensed", Typeface.BOLD)
    }

    fun single(text: String): Icon {
        val bmp = Bitmap.createBitmap(SIZE, SIZE, Bitmap.Config.ARGB_8888)
        val p = paint()
        fit(p, text, SIZE * 0.98f, SIZE * 1.0f)
        val fm = p.fontMetrics
        // centre the digits (no descenders) vertically
        val bounds = android.graphics.Rect()
        p.getTextBounds(text, 0, text.length, bounds)
        val y = SIZE / 2f - bounds.exactCenterY()
        Canvas(bmp).drawText(text, SIZE / 2f, if (bounds.height() > 0) y else SIZE / 2f - (fm.ascent + fm.descent) / 2, p)
        return Icon.createWithBitmap(bmp)
    }

    fun double(top: String, bottom: String): Icon {
        val bmp = Bitmap.createBitmap(SIZE, SIZE, Bitmap.Config.ARGB_8888)
        val c = Canvas(bmp)
        val p = paint()
        val widest = if (p.measureText(top) > p.measureText(bottom)) top else bottom
        fit(p, widest, SIZE * 0.98f, SIZE * 0.6f)
        val r = android.graphics.Rect()
        p.getTextBounds("0", 0, 1, r)
        val h = r.height().toFloat()
        val gap = (SIZE - 2 * h) / 3f
        c.drawText(top, SIZE / 2f, gap + h, p)
        c.drawText(bottom, SIZE / 2f, 2 * gap + 2 * h, p)
        return Icon.createWithBitmap(bmp)
    }

    private fun fit(p: Paint, text: String, maxWidth: Float, startSize: Float) {
        p.textSize = startSize
        while (p.textSize > 10f && p.measureText(text) > maxWidth) p.textSize -= 2f
    }
}
