// Tiny helpers the Razor components call. Kept local so nothing is fetched at runtime.
window.weatherApp = {
    // Repaints the page background for the current sky, e.g. "sky-rain-day night".
    setSky: function (classes) {
        try {
            document.body.className = classes || '';
        } catch (e) {
            console.warn('setSky failed', e);
        }
    },

    // Scrolls the hourly strip so "now" starts at the left edge.
    scrollToStart: function (selector) {
        try {
            const el = document.querySelector(selector);
            if (el) {
                el.scrollLeft = 0;
            }
        } catch (e) {
            console.warn('scrollToStart failed', e);
        }
    },

    focus: function (selector) {
        try {
            const el = document.querySelector(selector);
            if (el) {
                el.focus();
            }
        } catch (e) {
            console.warn('focus failed', e);
        }
    }
};
