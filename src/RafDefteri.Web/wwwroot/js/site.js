// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

(() => {
    const root = document.documentElement;
    root.dataset.theme = "dark";
    try {
        const preference = localStorage.getItem("rafdefteri.theme");
        if (preference === "light" || preference === "dark") root.dataset.theme = preference;
    } catch {}

    document.addEventListener("DOMContentLoaded", () => {
        const toggle = document.getElementById("theme-toggle");
        const update = () => toggle?.setAttribute("aria-pressed", String(root.dataset.theme === "dark"));
        update();
        toggle?.addEventListener("click", () => {
            root.dataset.theme = root.dataset.theme === "dark" ? "light" : "dark";
            try { localStorage.setItem("rafdefteri.theme", root.dataset.theme); } catch {}
            update();
        });

        initMemberNotifications();
        initAutocomplete();
        for (const controller of document.querySelectorAll("[data-select-all]")) {
            const checkboxes = [...controller.form.elements].filter(field => field.name === controller.dataset.selectAll);
            controller.closest("label").hidden = false;
            controller.addEventListener("change", () => {
                for (const checkbox of checkboxes) checkbox.checked = controller.checked;
            });
            for (const checkbox of checkboxes) checkbox.addEventListener("change", () => {
                const selected = checkboxes.filter(item => item.checked).length;
                controller.checked = selected === checkboxes.length;
                controller.indeterminate = selected > 0 && selected < checkboxes.length;
            });
        }
    });

    function initMemberNotifications() {
        const widget = document.querySelector("[data-member-notifications]");
        if (!widget) return;

        const button = widget.querySelector(".notification-toggle");
        const panel = widget.querySelector(".notification-panel");
        const count = widget.querySelector(".notification-count");
        const status = widget.querySelector(".notification-state");
        const list = widget.querySelector(".notification-list");
        const toasts = widget.querySelector(".notification-toasts");
        const content = widget.querySelector(".notification-content");
        const dismiss = widget.querySelector(".notification-dismiss");
        const storageKey = `rafdefteri.notifications.${widget.dataset.account}`;
        let state = new Map();
        let notifications = [];
        let request = null;

        const readState = () => {
            try {
                const saved = localStorage.getItem(storageKey);
                if (saved) state = new Map(JSON.parse(saved));
            } catch {}
        };
        const saveState = () => {
            try { localStorage.setItem(storageKey, JSON.stringify([...state])); } catch {}
        };
        const showStatus = message => {
            status.textContent = message;
            status.hidden = !message;
        };
        const card = (tag, className, notification) => {
            const element = document.createElement(tag);
            element.className = className;
            element.classList.toggle("notification-suspension", notification.isSuspension);
            const fields = content.content.cloneNode(true);
            fields.querySelector("strong").textContent = notification.title;
            fields.querySelector("p").textContent = notification.detail;
            fields.querySelector("small").textContent = notification.date;
            if (notification.href?.startsWith("/staff/")) {
                const link = document.createElement("a");
                link.href = notification.href;
                link.append(fields);
                element.append(link);
            } else element.append(fields);
            return element;
        };
        const showToast = notification => {
            const toast = card("div", "notification-toast", notification);
            const close = dismiss.content.cloneNode(true);
            close.querySelector("button").addEventListener("click", () => {
                toast.remove();
                button.focus();
            });
            toast.append(close);
            toasts.append(toast);
            const expire = () => {
                if (!toast.isConnected) return;
                if (toast.matches(":hover, :focus-within")) setTimeout(expire, 1000);
                else toast.remove();
            };
            setTimeout(expire, 9000);
        };
        const updateBadge = () => {
            const unread = notifications.filter(item => state.get(item.id) !== "read").length;
            count.textContent = unread;
            count.hidden = unread === 0;
        };
        const markRead = () => {
            for (const item of notifications) state.set(item.id, "read");
            saveState();
            updateBadge();
        };
        const refresh = async () => {
            if (request) return;
            if (!notifications.length) showStatus(status.dataset.loading);
            request = fetch(widget.dataset.endpoint, { headers: { Accept: "application/json" } });
            try {
                const response = await request;
                if (!response.ok) throw new Error("Notification request failed");
                notifications = await response.json();
                readState();
                const pending = notifications.filter(item => !state.has(item.id));
                state = new Map(notifications.map(item => [item.id, state.get(item.id) ?? "notified"]));
                list.replaceChildren(...notifications.map(item => card("li", "notification-item", item)));
                showStatus(notifications.length ? "" : status.dataset.empty);
                if (panel.hidden) {
                    if (widget.dataset.staff !== "yes") for (const item of pending.slice(0, 3)) showToast(item);
                    saveState();
                    updateBadge();
                } else {
                    markRead();
                }
            } catch {
                showStatus(status.dataset.error);
            } finally {
                request = null;
            }
        };
        const setOpen = open => {
            panel.hidden = !open;
            button.setAttribute("aria-expanded", String(open));
        };
        button.addEventListener("click", () => {
            const open = panel.hidden;
            setOpen(open);
            if (open) {
                toasts.replaceChildren();
                if (notifications.length) markRead();
                refresh();
            }
        });
        document.addEventListener("click", event => {
            if (!widget.contains(event.target)) setOpen(false);
        });
        document.addEventListener("keydown", event => {
            if (event.key === "Escape" && !panel.hidden) {
                setOpen(false);
                button.focus();
            }
        });
        refresh();
        setInterval(() => { if (!document.hidden) refresh(); }, 60000);
    }

    function initAutocomplete() {
        const inputs = document.querySelectorAll("input[data-suggest]");
        for (const [index, input] of [...inputs].entries()) {
            const endpoint = input.getAttribute("data-suggest");
            if (!endpoint) continue;

            const openOnFocus = input.getAttribute("data-suggest-on-focus") === "true";
            const autoSubmit = input.getAttribute("data-suggest-submit") === "true";
            const followSuggestion = input.name === "q" || input.dataset.suggestNavigate === "true";

            const wrap = document.createElement("div");
            wrap.className = "suggest-wrap";
            input.parentNode.insertBefore(wrap, input);
            wrap.appendChild(input);

            const list = document.createElement("ul");
            list.className = "suggest-list";
            list.setAttribute("role", "listbox");
            list.id = `suggestions-${index}`;
            input.setAttribute("role", "combobox");
            input.setAttribute("aria-autocomplete", "list");
            input.setAttribute("aria-controls", list.id);
            input.setAttribute("aria-expanded", "false");
            list.hidden = true;
            wrap.appendChild(list);
            const selection = document.createElement("span");
            selection.className = "suggest-selection";
            selection.setAttribute("role", "status");
            wrap.appendChild(selection);

            let items = [];
            let activeIndex = -1;
            let timer = null;
            let controller = null;

            const close = () => {
                clearTimeout(timer);
                controller?.abort();
                list.hidden = true;
                input.setAttribute("aria-expanded", "false");
                input.removeAttribute("aria-activedescendant");
                activeIndex = -1;
            };

            const highlight = () => {
                const nodes = list.children;
                for (let i = 0; i < nodes.length; i++) {
                    nodes[i].classList.toggle("active", i === activeIndex);
                    nodes[i].setAttribute("aria-selected", String(i === activeIndex));
                }
                if (nodes[activeIndex]) {
                    input.setAttribute("aria-activedescendant", nodes[activeIndex].id);
                    nodes[activeIndex].scrollIntoView({ block: "nearest" });
                }
            };

            const hidden = input.dataset.target ? document.getElementById(input.dataset.target) : null;
            const validateChoice = () => {
                if (hidden) input.setCustomValidity(hidden.value || !input.value ? "" :
                    (root.lang === "en" ? "Choose a result from the list." : "Listeden bir sonuç seçin."));
            };
            const selectItem = item => {
                if (hidden) hidden.value = item.value;
                input.value = hidden ? item.label : item.value ?? "";
                validateChoice();
                close();
                if (item.href && typeof item.href === "string" && item.href.startsWith("/") && !item.href.startsWith("//") && followSuggestion) {
                    window.location.assign(item.href);
                    return;
                }
                if (autoSubmit && input.form) {
                    input.form.requestSubmit();
                } else {
                    selection.textContent = hidden ? item.meta : item.label ?? "";
                }
            };

            const render = data => {
                items = Array.isArray(data) ? data : [];
                list.textContent = "";
                activeIndex = -1;
                if (items.length === 0) {
                    close();
                    return;
                }
                for (let i = 0; i < items.length; i++) {
                    const item = items[i];
                    const li = document.createElement("li");
                    li.className = "suggest-item";
                    li.setAttribute("role", "option");
                    li.id = `${list.id}-${list.children.length}`;
                    li.setAttribute("aria-selected", "false");

                    if (item.cover) {
                        const cover = new Image();
                        cover.src = item.cover;
                        cover.alt = "";
                        li.appendChild(cover);
                    }
                    const title = document.createElement("span");
                    title.className = "suggest-label";
                    title.textContent = item.label ?? item.value ?? "";
                    li.appendChild(title);

                    if (item.meta) {
                        const meta = document.createElement("span");
                        meta.className = "suggest-meta";
                        meta.textContent = item.meta;
                        li.appendChild(meta);
                    }

                    li.addEventListener("pointerdown", ev => ev.preventDefault());
                    li.addEventListener("click", () => selectItem(item));
                    list.appendChild(li);
                }
                list.hidden = false;
                input.setAttribute("aria-expanded", "true");
            };

            const fetchSuggestions = async query => {
                if (controller) controller.abort();
                const request = new AbortController();
                controller = request;
                const sep = endpoint.includes("?") ? "&" : "?";
                const url = `${endpoint}${sep}q=${encodeURIComponent(query)}`;
                try {
                    const res = await fetch(url, {
                        signal: request.signal,
                        headers: { "Accept": "application/json" }
                    });
                    if (request.signal.aborted) return;
                    if (!res.ok) {
                        close();
                        return;
                    }
                    const json = await res.json();
                    if (!request.signal.aborted && document.activeElement === input) render(json);
                } catch {
                    // Ignore aborts / transient network cancellations
                }
            };

            const schedule = immediate => {
                const q = input.value.trim();
                close();
                if (!openOnFocus && q.length === 0) return;
                timer = setTimeout(() => fetchSuggestions(q), immediate ? 0 : 220);
            };

            input.addEventListener("input", () => {
                if (hidden) hidden.value = "";
                validateChoice();
                selection.textContent = "";
                schedule(false);
            });
            input.addEventListener("focus", () => {
                if (openOnFocus || input.value.trim().length > 0) schedule(true);
            });
            input.addEventListener("blur", close);
            input.addEventListener("keydown", ev => {
                if (ev.key === "Escape") {
                    close();
                    return;
                }
                if (list.hidden || items.length === 0) return;
                if (ev.key === "ArrowDown") {
                    ev.preventDefault();
                    activeIndex = (activeIndex + 1) % items.length;
                    highlight();
                } else if (ev.key === "ArrowUp") {
                    ev.preventDefault();
                    activeIndex = (activeIndex - 1 + items.length) % items.length;
                    highlight();
                } else if (ev.key === "Enter" && (activeIndex >= 0 || (hidden && items.length === 1))) {
                    ev.preventDefault();
                    selectItem(items[Math.max(0, activeIndex)]);
                }
            });
        }
    }

    document.querySelector("[data-print]")?.addEventListener("click", () => window.print());
    document.addEventListener("submit", event => {
        if (event.defaultPrevented) return;
        const form = event.target;
        if (!(form instanceof HTMLFormElement)) return;
        if (form.dataset.submitting === "true") {
            event.preventDefault();
            return;
        }
        form.dataset.submitting = "true";
        form.setAttribute("aria-busy", "true");
        if (event.submitter) event.submitter.disabled = true;
    });

    window.addEventListener("pageshow", () => {
        for (const form of document.querySelectorAll("form[data-submitting]")) {
            delete form.dataset.submitting;
            form.removeAttribute("aria-busy");
            for (const button of form.querySelectorAll("button[disabled]")) button.disabled = false;
        }
    });
})();

document.addEventListener("DOMContentLoaded", () => {
    const period = document.querySelector(".loan-period");
    if (!period) return;
    const input = period.querySelector("input");
    const output = period.querySelector("output");
    const hint = output.textContent;
    const options = period.querySelectorAll("[data-days]");
    const dateFormat = new Intl.DateTimeFormat(document.documentElement.lang, { dateStyle: "long", timeZone: "UTC" });
    function updateDueDate() {
        for (const option of options) option.setAttribute("aria-pressed", String(option.dataset.days === input.value));
        const custom = input.value && input.validity.valid;
        output.classList.toggle("has-date", Boolean(custom));
        if (!custom) {
            output.textContent = input.validity.valid ? hint : input.validationMessage;
            return;
        }
        const due = new Date(period.dataset.today + "T00:00:00Z");
        due.setUTCDate(due.getUTCDate() + input.valueAsNumber);
        output.textContent = output.dataset.due + " · " + dateFormat.format(due);
    }
    input.addEventListener("input", updateDueDate);
    for (const option of options) option.addEventListener("click", () => {
        input.value = option.dataset.days;
        updateDueDate();
    });
    updateDueDate();
});

// Include collapsed records in printed reports, keeping the reader's selection.
window.addEventListener("beforeprint", () => {
    for (const group of document.querySelectorAll("details.fold:not([open])")) {
        group.dataset.printOpened = "";
        group.open = true;
    }
});
window.addEventListener("afterprint", () => {
    for (const group of document.querySelectorAll("[data-print-opened]")) {
        delete group.dataset.printOpened;
        group.open = false;
    }
});
