// SPDX-License-Identifier: MIT
(() => {
    const get = id => document.getElementById(id);
    const t = (tr, en) => document.documentElement.lang === 'en' ? en : tr;
    const editor = get('summary-text'), form = get('draft-form');
    const status = get('draft-status'), sources = get('draft-sources'), output = get('draft-output');
    const count = text => (text.match(/\S+/g) || []).length + t(' kelime', ' words');
    function update() {
        get('summary-count').textContent = count(editor.value) + t(' · Hedef 80–120', ' · Target 80–120');
        editor.form.querySelector('button').disabled = !editor.value.trim();
    }
    editor.addEventListener('input', update);
    update();
    output.querySelector('button').onclick = () => {
        if (editor.value !== editor.defaultValue && editor.value.trim() &&
            !confirm(t('Yaptığınız değişikliklerin üzerine yazılsın mı?', 'Replace your unsaved edits?'))) return;
        editor.value = output.querySelector('p').textContent;
        update();
        editor.focus();
    };
    form.onsubmit = async event => {
        event.preventDefault();
        const button = form.querySelector('button');
        const model = get('draft-model');
        const payload = new FormData(form);
        model.disabled = button.disabled = true;
        output.hidden = sources.hidden = true;
        sources.open = false;
        const list = sources.querySelector('.fold-body');
        list.replaceChildren();
        status.textContent = t('Kaynaklar aranıyor ve taslak hazırlanıyor…', 'Searching and drafting…');
        try {
            const response = await fetch(form.action, {method:'POST', body:payload});
            if (!response.ok || response.redirected) throw new Error();
            const data = await response.json();
            for (const source of data.sources) {
                const link = document.createElement('a'), snippet = document.createElement('p');
                if (!/^https?:\/\//i.test(source.url)) continue;
                link.href = source.url;
                link.target = '_blank';
                link.rel = 'noopener noreferrer';
                link.textContent = source.name + ' ↗';
                snippet.textContent = source.text;
                list.append(link, snippet);
            }
            sources.hidden = !list.childElementCount;
            sources.querySelector('span').textContent = data.sources.length;
            const draft = data.draft;
            if (!draft) {
                status.textContent = sources.hidden
                    ? t('Yeterli kaynak bulunamadı. Bağlantıyı, kitap adını ve yazarı kontrol edin veya özeti kendiniz yazın.', 'No matching source. Check the connection, title and author or write your own summary.')
                    : t('Taslak alınamadı. Kaynakları kullanın, modeli değiştirin veya daha sonra tekrar deneyin.', 'No draft available. Use the sources, change model or retry later.');
                return;
            }
            output.querySelector('strong').textContent = [draft.provider, draft.model, count(draft.text)].join(' · ');
            output.querySelector('p').textContent = draft.text;
            output.hidden = false;
            status.textContent = draft.inRange ? t('Taslak hazır. Kaynaklarla karşılaştırın.', 'Draft ready. Check against the sources.')
                : t('Taslak hedef uzunluğun dışında. Aktardıktan sonra düzenleyin.', 'Outside the target length. Edit after copying.');
        } catch {
            status.textContent = t('İstek tamamlanamadı. Bağlantınızı ve oturumunuzu kontrol edip tekrar deneyin.', 'Check your connection and session, then retry.');
        } finally {
            model.disabled = button.disabled = false;
        }
    };
})();
