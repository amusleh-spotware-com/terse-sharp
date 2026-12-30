(() => {
    const root = document.documentElement;
    const saved = localStorage.getItem('terse-theme');
    const key = location.hash.slice(1);

    if (saved) root.dataset.theme = saved;

    if (key) {
        sessionStorage.setItem('terse-key', key);
        history.replaceState(null, '', location.pathname + location.search);
    }

    const theme = () => root.dataset.theme || (matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light');

    window.terse = {
        token: () => sessionStorage.getItem('terse-key') || '',
        theme,
        switchTheme: () => {
            root.dataset.theme = theme() === 'dark' ? 'light' : 'dark';
            localStorage.setItem('terse-theme', root.dataset.theme);
            return root.dataset.theme;
        },
        copy: text => navigator.clipboard.writeText(text),
    };
})();
