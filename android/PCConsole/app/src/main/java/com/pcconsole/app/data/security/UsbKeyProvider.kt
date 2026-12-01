package com.pcconsole.app.data.security

import android.content.ContentProvider
import android.content.ContentValues
import android.content.UriMatcher
import android.database.Cursor
import android.database.MatrixCursor
import android.net.Uri

/**
 * ContentProvider protected by `android.permission.DUMP` so only the authorized desktop ADB shell
 * (after `dumpsys package` ownership verification) can push the PC's TLS certificate fingerprint.
 */
class UsbKeyProvider : ContentProvider() {

    companion object {
        const val AUTHORITY = "com.pcconsole.app.usb"
        private const val ROUTE_PIN = 1

        private val uriMatcher = UriMatcher(UriMatcher.NO_MATCH).apply {
            addURI(AUTHORITY, "pin", ROUTE_PIN)
        }
    }

    override fun onCreate(): Boolean = true

    override fun query(
        uri: Uri,
        projection: Array<out String>?,
        selection: String?,
        selectionArgs: Array<out String>?,
        sortOrder: String?
    ): Cursor? {
        val ctx = context ?: return null
        if (uriMatcher.match(uri) != ROUTE_PIN) return null
        val fp = UsbPinStorage(ctx).getPinnedFingerprint()
        val cursor = MatrixCursor(arrayOf("fp"))
        if (fp != null) {
            cursor.addRow(arrayOf(fp))
        }
        return cursor
    }

    override fun getType(uri: Uri): String? = when (uriMatcher.match(uri)) {
        ROUTE_PIN -> "vnd.android.cursor.item/vnd.pcconsole.usb.pin"
        else -> null
    }

    override fun insert(uri: Uri, values: ContentValues?): Uri? {
        val ctx = context ?: return null
        if (uriMatcher.match(uri) != ROUTE_PIN) return null
        val fp = values?.getAsString("fp") ?: return null
        return if (UsbPinStorage(ctx).savePinnedFingerprint(fp)) uri else null
    }

    override fun delete(uri: Uri, selection: String?, selectionArgs: Array<out String>?): Int {
        val ctx = context ?: return 0
        if (uriMatcher.match(uri) != ROUTE_PIN) return 0
        UsbPinStorage(ctx).clear()
        return 1
    }

    override fun update(
        uri: Uri,
        values: ContentValues?,
        selection: String?,
        selectionArgs: Array<out String>?
    ): Int {
        return if (insert(uri, values) != null) 1 else 0
    }
}
