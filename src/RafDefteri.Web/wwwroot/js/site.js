// SPDX-FileCopyrightText: 2026 Xolmir
// SPDX-License-Identifier: MIT

(() => {
    const root = document.documentElement;
    const mode = window.matchMedia("(prefers-color-scheme: dark)");
    try {
        const preference = localStorage.getItem("rafdefteri.theme");
        if (preference === "light" || preference === "dark") root.dataset.theme = preference;
    } catch {}

    document.addEventListener("DOMContentLoaded", () => {
        const toggle = document.getElementById("theme-toggle");
        const update = () => toggle?.setAttribute("aria-pressed", String((root.dataset.theme ?? (mode.matches ? "dark" : "light")) === "dark"));
        update();
        mode.addEventListener("change", update);
        toggle?.addEventListener("click", () => {
            root.dataset.theme = (root.dataset.theme ?? (mode.matches ? "dark" : "light")) === "dark" ? "light" : "dark";
            try { localStorage.setItem("rafdefteri.theme", root.dataset.theme); } catch {}
            update();
        });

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

            const selectItem = item => {
                input.value = item.value ?? "";
                close();
                if (item.href && typeof item.href === "string" && item.href.startsWith("/") && !item.href.startsWith("//") && followSuggestion) {
                    window.location.assign(item.href);
                    return;
                }
                if (autoSubmit && input.form) {
                    input.form.requestSubmit();
                } else {
                    selection.textContent = item.label ?? "";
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
                } else if (ev.key === "Enter" && activeIndex >= 0) {
                    ev.preventDefault();
                    selectItem(items[activeIndex]);
                }
            });
        }
    }

    document.addEventListener("submit", event => {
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
