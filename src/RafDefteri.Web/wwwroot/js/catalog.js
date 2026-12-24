// SPDX-License-Identifier: MIT
(() => {
    const slides = document.querySelectorAll(".slide");
    let index = 0;
    for (const button of document.querySelectorAll("[data-step]")) {
        button.addEventListener("click", () => {
            slides[index].hidden = true;
            index = (index + Number(button.dataset.step) + slides.length) % slides.length;
            slides[index].hidden = false;
            document.getElementById("position").textContent = String(index + 1).padStart(2, "0");
        });
    }

    const key = "rafdefteri.saved." + (document.body.dataset.reader || "guest");
    const grid = document.getElementById("saved-books");
    const english = document.documentElement.lang === "en";
    function read() {
        try {
            const list = JSON.parse(localStorage.getItem(key) || "[]");
            return list.filter(item => item && /^\d+$/.test(item.id) && typeof item.title === "string");
        } catch { return []; }
    }
    function render() {
        const list = read();
        if (grid) {
            grid.replaceChildren();
            document.getElementById("no-saved").hidden = list.length > 0;
            for (const item of list) {
                const tile = document.getElementById("saved-item").content.cloneNode(true);
                tile.querySelector("a").href = "/books/" + item.id;
                tile.querySelector("h3").textContent = item.title;
                tile.querySelector(".author").textContent = item.author;
                const cover = tile.querySelector(".cover");
                if (/^\/images\/covers\/\d+\.jpg$/.test(item.cover)) {
                    const image = new Image();
                    image.className = "cover";
                    image.alt = "";
                    image.src = item.cover;
                    cover.replaceWith(image);
                } else cover.textContent = item.title;
                Object.assign(tile.querySelector("button").dataset, { id: item.id, title: item.title });
                grid.append(tile);
            }
        }
        for (const b of document.querySelectorAll(".bookmark")) {
            const active = list.some(item => item.id === b.dataset.id);
            const action = active ? (english ? "Remove from saved" : "Kaydedilenlerden kaldır") : (english ? "Save" : "Kaydet");
            b.setAttribute("aria-pressed", String(active));
            b.setAttribute("aria-label", action + " · " + b.dataset.title);
            b.title = action;
        }
    }
    document.addEventListener("click", event => {
        const b = event.target.closest(".bookmark");
        if (!b) return;
        const list = read();
        const { id, title, author, cover } = b.dataset;
        const rest = list.filter(item => item.id !== id);
        if (list.length === rest.length) rest.unshift({ id, title, author, cover });
        try { localStorage.setItem(key, JSON.stringify(rest)); }
        catch {
            alert(english ? "Browser storage unavailable." : "Tarayıcı depolama alanına erişilemedi.");
            return;
        }
        render();
    });
    window.addEventListener("storage", render);
    window.addEventListener("pageshow", render);
    render();
})();

const authorFilter = document.getElementById("author-filter");
if (authorFilter) {
    const choices = document.querySelectorAll(".author-picker label");
    authorFilter.addEventListener("input", () => {
        const term = authorFilter.value.trim().toLocaleLowerCase("tr");
        let matches = 0;
        for (const choice of choices) {
            const matchesTerm = choice.textContent.toLocaleLowerCase("tr").includes(term);
            choice.hidden = !matchesTerm && !choice.querySelector("input").checked;
            if (matchesTerm) matches++;
        }
        document.querySelector(".author-picker .empty").hidden = matches > 0;
    });
    authorFilter.addEventListener("keydown", event => {
        if (event.key === "Enter") event.preventDefault();
    });
}
