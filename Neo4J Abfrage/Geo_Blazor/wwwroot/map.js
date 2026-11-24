window.geoMap = (() => {
    let map;
    let markers;
    let connections;
    let routeLine;

    function render(elementId, places, links, routePlaces) {
        if (!window.L) return;

        if (!map) {
            map = L.map(elementId, { zoomControl: true }).setView([47.6, 14.2], 7);
            L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
                maxZoom: 19,
                attribution: '&copy; OpenStreetMap-Mitwirkende'
            }).addTo(map);
            markers = L.layerGroup().addTo(map);
            connections = L.layerGroup().addTo(map);
        }

        markers.clearLayers();
        connections.clearLayers();
        if (routeLine) routeLine.remove();

        const validPlaces = places.filter(place => place.latitude != null && place.longitude != null);
        const byId = new Map(validPlaces.map(place => [place.id, place]));
        links.forEach(link => {
            const from = byId.get(link.vonId);
            const to = byId.get(link.nachId);
            if (!from || !to) return;

            const city = link.typ === 'VERBUNDEN_MIT';
            L.polyline([[from.latitude, from.longitude], [to.latitude, to.longitude]], {
                color: city ? '#64748b' : '#f59e0b',
                weight: 4,
                opacity: city ? 0.8 : 0.9,
                dashArray: city ? null : '8 8'
            }).bindTooltip(`${escapeHtml(from.name)} → ${escapeHtml(to.name)}`)
                .addTo(connections);
        });
        validPlaces.forEach(place => {
            L.marker([place.latitude, place.longitude])
                .bindPopup(`<strong>${escapeHtml(place.name)}</strong><br><small>${escapeHtml(place.id)}</small>`)
                .addTo(markers);
        });

        const validRoute = routePlaces.filter(place => place.latitude != null && place.longitude != null);
        if (validRoute.length > 1) {
            routeLine = L.polyline(validRoute.map(place => [place.latitude, place.longitude]), {
                color: '#2563eb', weight: 7, opacity: 0.95
            }).addTo(map);
        }

        const points = validRoute.length > 0 ? validRoute : validPlaces;
        if (points.length > 0) {
            map.fitBounds(L.latLngBounds(points.map(place => [place.latitude, place.longitude])), { padding: [28, 28] });
        }

        requestAnimationFrame(() => {
            map.invalidateSize({ animate: false });
            setTimeout(() => map.invalidateSize({ animate: false }), 150);
        });
    }

    function escapeHtml(value) {
        return String(value).replace(/[&<>'"]/g, character => ({
            '&': '&amp;', '<': '&lt;', '>': '&gt;', "'": '&#39;', '"': '&quot;'
        }[character]));
    }

    return { render };
})();
