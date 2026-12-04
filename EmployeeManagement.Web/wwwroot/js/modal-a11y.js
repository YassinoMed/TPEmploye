// Accessible modal helper: focuses the first control on open, traps Tab,
// closes on Escape (via the cancel button) and restores focus on close.
window.modalA11y = (function () {
    const states = {};

    const focusableSelector = [
        'a[href]',
        'button:not([disabled])',
        'input:not([disabled])',
        'select:not([disabled])',
        'textarea:not([disabled])',
        '[tabindex]:not([tabindex="-1"])'
    ].join(',');

    function getFocusable(root) {
        return Array.from(root.querySelectorAll(focusableSelector))
            .filter(function (el) {
                return el.offsetParent !== null || el === document.activeElement;
            });
    }

    function open(id, dialog) {
        if (states[id]) {
            return;
        }

        const previous = document.activeElement;

        const onKeyDown = function (event) {
            if (event.key === 'Escape') {
                event.preventDefault();
                const cancelButton = dialog.querySelector('[data-modal-cancel]');
                if (cancelButton) {
                    cancelButton.click();
                }
                return;
            }

            if (event.key !== 'Tab') {
                return;
            }

            const items = getFocusable(dialog);
            if (items.length === 0) {
                event.preventDefault();
                dialog.focus();
                return;
            }

            const first = items[0];
            const last = items[items.length - 1];

            if (event.shiftKey && document.activeElement === first) {
                event.preventDefault();
                last.focus();
            } else if (!event.shiftKey && document.activeElement === last) {
                event.preventDefault();
                first.focus();
            }
        };

        document.addEventListener('keydown', onKeyDown, true);
        states[id] = { previous: previous, onKeyDown: onKeyDown };

        const items = getFocusable(dialog);
        (items[0] || dialog).focus();
    }

    function close(id) {
        const state = states[id];
        if (!state) {
            return;
        }

        document.removeEventListener('keydown', state.onKeyDown, true);
        delete states[id];

        if (state.previous && state.previous.isConnected && typeof state.previous.focus === 'function') {
            state.previous.focus();
        }
    }

    return { open: open, close: close };
})();
