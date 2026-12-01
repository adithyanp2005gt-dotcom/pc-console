package com.pcconsole.app

import android.app.Application
import com.pcconsole.app.data.local.AppDatabase

class PCConsoleApplication : Application() {
    val database: AppDatabase by lazy { AppDatabase.getDatabase(this) }

    override fun onCreate() {
        super.onCreate()
        instance = this
    }

    companion object {
        lateinit var instance: PCConsoleApplication
            private set
    }
}

