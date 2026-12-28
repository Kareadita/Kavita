(function (config) {
    var sdk = window.GrafanaFaroWebSdk;
    if (!sdk) return;

    function user() {
        try { return JSON.parse(localStorage.getItem('kavita-user')); } catch (e) { return null; }
    }
    function clean(item) {
        return JSON.parse(JSON.stringify(item)
            .replace(/(apiKey=)[^&"\\\s]*/gi, '$1')
            .replace(/\?[^"\\\s:#)]*/g, '')
            .replace(/(\/person\/)[^"\\\s/?#:)]+/g, '$1:name'));
    }
    function viewName() {
        var base = new URL(document.baseURI).pathname;
        return ('/' + location.pathname.slice(base.length))
            .replace(/\/\d+(?=\/|$)/g, '/:id')
            .replace(/^\/person\/.+/, '/person/:name');
    }

    var main = document.querySelector('script[src*="main-"]');
    var faro = sdk.initializeFaro({
        app: {
            name: 'kavita-ui',
            version: config.version,
            release: main ? main.getAttribute('src').replace(/^.*main-|\.js.*$/g, '') : undefined
        },
        sessionTracking: { samplingRate: config.sampleRate },
        transports: [new sdk.FetchTransport({
            url: config.baseUrl + 'api/telemetry/collect',
            requestOptions: { headers: { Authorization: function () {
                var u = user(); return u && u.token ? 'Bearer ' + u.token : '';
            } } }
        })],
        instrumentations: sdk.getWebInstrumentations({ captureConsole: false }),
        webVitalsInstrumentation: { trackAttributionSources: true },
        beforeSend: function (item) { return user() ? clean(item) : null; }
    });

    // Angular's ErrorHandler logs as console.error('ERROR', error)
    var originalError = console.error;
    console.error = function (prefix, error) {
        if (prefix === 'ERROR' && error instanceof Error) faro.api.pushError(error);
        return originalError.apply(console, arguments);
    };

    // Groups every signal by screen
    var lastView;
    function updateView() {
        var name = viewName();
        if (name === lastView) return;
        lastView = name;
        faro.api.setView({ name: name });
    }
    ['pushState', 'replaceState'].forEach(function (method) {
        var original = history[method];
        history[method] = function () {
            var result = original.apply(this, arguments);
            updateView();
            return result;
        };
    });
    window.addEventListener('popstate', updateView);
    updateView();

    setInterval(function () {
        if (document.visibilityState !== 'visible') return;
        var values = {
            dom_nodes: document.getElementsByTagName('*').length,
            images: document.images.length,
            canvases: document.getElementsByTagName('canvas').length
        };
        if (performance.memory) values.js_heap_used_mb = Math.round(performance.memory.usedJSHeapSize / 1048576);
        faro.api.pushMeasurement({ type: 'kavita_memory', values: values });
    }, 60000);

    // What blocked the UI, and which script was running
    var supported = window.PerformanceObserver && PerformanceObserver.supportedEntryTypes || [];
    if (supported.indexOf('long-animation-frame') === -1) return;
    var lastSent = 0;
    new PerformanceObserver(function (list) {
        list.getEntries().forEach(function (frame) {
            if (frame.blockingDuration < 150 || Date.now() - lastSent < 2000) return;
            lastSent = Date.now();
            var top = (frame.scripts || []).slice().sort(function (a, b) { return b.duration - a.duration; })[0];
            faro.api.pushEvent('long_animation_frame', {
                duration_ms: String(Math.round(frame.duration)),
                blocking_ms: String(Math.round(frame.blockingDuration)),
                script_ms: top ? String(Math.round(top.duration)) : '0',
                script_invoker: top ? String(top.invoker || '') : '',
                script_source: top ? String(top.sourceURL || '').split('/').pop() + ':' + (top.sourceFunctionName || '?') + ':' + (top.sourceCharPosition || 0) : ''
            });
        });
    }).observe({ type: 'long-animation-frame', buffered: true });
})(__CONFIG__);
