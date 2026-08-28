// Backs LocalStorageAppStorage. Kept in plain script rather than a JS module so it is in
// place before the first render, the same way the shared app.js is.
window.weatherStorage = {
    get: function (key) {
        try {
            return localStorage.getItem(key);
        } catch (e) {
            // Private windows and blocked site data throw on access, not on write.
            console.warn("weatherStorage.get failed for", key, e);
            return null;
        }
    },

    set: function (key, value, written, prefix, timeSuffix) {
        try {
            localStorage.setItem(key, value);
            localStorage.setItem(key + timeSuffix, written);
            return "ok";
        } catch (e) {
            // Out of quota. Drop the oldest entries under the same prefix and retry after
            // each one: this store holds re-downloadable forecasts, so the cost of losing
            // the tail is one network round trip.
            try {
                var stamps = Object.keys(localStorage)
                    .filter(function (k) { return k.startsWith(prefix) && k.endsWith(timeSuffix); })
                    .map(function (k) { return { stampKey: k, written: localStorage.getItem(k) || "" }; })
                    .sort(function (a, b) { return a.written.localeCompare(b.written); });

                for (var i = 0; i < stamps.length; i++) {
                    var stampKey = stamps[i].stampKey;
                    var entryKey = stampKey.slice(0, -timeSuffix.length);

                    if (entryKey === key) {
                        continue; // Never evict the entry currently being written.
                    }

                    localStorage.removeItem(stampKey);
                    localStorage.removeItem(entryKey);

                    try {
                        localStorage.setItem(key, value);
                        localStorage.setItem(key + timeSuffix, written);
                        return "evicted";
                    } catch (retry) {
                        // Still short; keep dropping.
                    }
                }

                return "full";
            } catch (recoveryError) {
                console.error("weatherStorage.set could not recover space for", key, recoveryError);
                return "unavailable";
            } finally {
                console.warn("weatherStorage.set hit the storage quota for", key, e);
            }
        }
    },

    remove: function (key, timeSuffix) {
        try {
            localStorage.removeItem(key);
            localStorage.removeItem(key + timeSuffix);
        } catch (e) {
            console.warn("weatherStorage.remove failed for", key, e);
        }
    },

    keys: function (prefix, timeSuffix) {
        try {
            return Object.keys(localStorage).filter(function (k) {
                return k.startsWith(prefix) && !k.endsWith(timeSuffix);
            });
        } catch (e) {
            console.warn("weatherStorage.keys failed for", prefix, e);
            return [];
        }
    }
};
