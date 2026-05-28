const nodeColors = {
    class: ["#d9bd80", "#3a2b15"],
    notable: ["#b99048", "#302313"],
    keystone: ["#b56d63", "#301515"],
    mastery: ["#51799f", "#142334"],
    jewel: ["#5d9b7b", "#142c22"],
    ascendancy: ["#8760a6", "#261635"],
    attribute: ["#87946a", "#222719"],
    small: ["#71717a", "#1f1f24"],
    hidden: ["#3f3f46", "#151518"],
};

const nodeSizes = {
    class: [7, 30],
    notable: [4.2, 22],
    keystone: [5.5, 30],
    mastery: [4, 20],
    jewel: [4, 19],
    ascendancy: [3.8, 19],
    attribute: [2.1, 13],
    small: [1.8, 11],
    hidden: [1.2, 6],
};

export async function createSkillTreeViewer(canvas, stage, dotNet, options) {
    const viewer = new SkillTreeViewer(canvas, stage, dotNet, options ?? {});
    await viewer.initialize();
    return {
        setSearch: value => viewer.setSearch(value),
        setFilters: value => viewer.setFilters(value),
        focusStart: value => viewer.focusStart(value),
        fitToTree: () => viewer.fitToTree(),
        resetZoom: () => viewer.resetZoom(),
        clearSelection: () => viewer.clearSelection(),
        dispose: () => viewer.dispose(),
    };
}

class SkillTreeViewer {
    constructor(canvas, stage, dotNet, options) {
        this.canvas = canvas;
        this.stage = stage || canvas.parentElement || canvas;
        this.ctx = canvas.getContext("2d", { alpha: false });
        this.dotNet = dotNet;
        this.dataUrl = options.dataUrl;
        this.skillAtlasUrl = options.skillAtlasUrl;
        this.skillAtlasMetaUrl = options.skillAtlasMetaUrl;
        this.lineAtlasUrl = options.lineAtlasUrl;
        this.lineAtlasMetaUrl = options.lineAtlasMetaUrl;
        this.frameAtlasUrl = options.frameAtlasUrl;
        this.frameAtlasMetaUrl = options.frameAtlasMetaUrl;
        this.backgroundTextureUrl = options.backgroundTextureUrl;
        this.backgroundTextureImage = null;
        this.backgroundPattern = null;
        this.classBackgroundConfigs = Array.isArray(options.classBackgrounds) ? options.classBackgrounds : [];
        this.classBackgrounds = [];
        this.skillAtlasImage = null;
        this.skillFrames = new Map();
        this.lineAtlasImage = null;
        this.lineFrames = new Map();
        this.frameAtlasImage = null;
        this.frameFrames = new Map();
        this.storageKey = options.storageKey ?? "sift.skillTree.selection";
        this.pixelRatio = window.devicePixelRatio || 1;
        this.nodes = [];
        this.nodesByKey = new Map();
        this.groups = new Map();
        this.edges = [];
        this.startNodes = new Map();
        this.search = "";
        this.searchMatches = new Set();
        this.selected = new Set();
        this.hovered = null;
        this.tooltipVisible = false;
        this.dragging = false;
        this.pointer = { x: 0, y: 0 };
        this.dragStart = { x: 0, y: 0 };
        this.lastDrag = { x: 0, y: 0 };
        this.scale = 0.04;
        this.fitScale = 0.04;
        this.didInitialFit = false;
        this.offsetX = 0;
        this.offsetY = 0;
        this.bounds = { minX: -1000, minY: -1000, maxX: 1000, maxY: 1000 };
        this.filters = {
            showSmallNodes: true,
            showAscendancies: true,
            showMasteries: true,
            showJewelSockets: true,
            anointableOnly: false,
        };
        this.animationFrame = 0;
        this.resizeObserver = null;

        this.onPointerDown = event => this.pointerDown(event);
        this.onPointerMove = event => this.pointerMove(event);
        this.onPointerUp = event => this.pointerUp(event);
        this.onPointerLeave = () => {
            this.hideTooltip();
            this.requestRender();
        };
        this.onWheel = event => this.wheel(event);
        this.onContextMenu = event => event.preventDefault();
        this.onResize = () => this.resize();
    }

    async initialize() {
        const [data] = await Promise.all([
            this.fetchJson(this.dataUrl),
            this.loadSkillAtlas(),
            this.loadVisualAssets(),
            this.loadLineAndFrameAtlases(),
        ]);
        this.prepareData(data);
        this.loadSelection();
        this.attachEvents();
        this.resize();
        this.fitToTree();

        await this.dotNet.invokeMethodAsync("OnSkillTreeReady", {
            nodeCount: this.nodes.length,
            notableCount: this.nodes.filter(n => n.type === "notable").length,
            selectedCount: this.selected.size,
        });
    }

    async fetchJson(url) {
        const response = await fetch(url, { cache: "force-cache" });
        if (!response.ok)
            throw new Error(`HTTP ${response.status}`);

        return await response.json();
    }

    async loadSkillAtlas() {
        if (!this.skillAtlasUrl || !this.skillAtlasMetaUrl)
            return;

        try {
            const [meta, image] = await Promise.all([
                this.fetchJson(this.skillAtlasMetaUrl),
                loadImage(this.skillAtlasUrl),
            ]);

            this.skillAtlasImage = image;
            this.skillFrames = new Map(Object.entries(meta.frames ?? {}));
        } catch {
            this.skillAtlasImage = null;
            this.skillFrames = new Map();
        }
    }

    async loadLineAndFrameAtlases() {
        const tasks = [];

        if (this.lineAtlasUrl && this.lineAtlasMetaUrl) {
            tasks.push(loadAtlas(this.lineAtlasUrl, this.lineAtlasMetaUrl, url => this.fetchJson(url))
                .then(atlas => {
                    this.lineAtlasImage = atlas.image;
                    this.lineFrames = atlas.frames;
                })
                .catch(() => {
                    this.lineAtlasImage = null;
                    this.lineFrames = new Map();
                }));
        }

        if (this.frameAtlasUrl && this.frameAtlasMetaUrl) {
            tasks.push(loadAtlas(this.frameAtlasUrl, this.frameAtlasMetaUrl, url => this.fetchJson(url))
                .then(atlas => {
                    this.frameAtlasImage = atlas.image;
                    this.frameFrames = atlas.frames;
                })
                .catch(() => {
                    this.frameAtlasImage = null;
                    this.frameFrames = new Map();
                }));
        }

        await Promise.all(tasks);
    }

    async loadVisualAssets() {
        const imageTasks = [];

        if (this.backgroundTextureUrl) {
            imageTasks.push(loadImage(this.backgroundTextureUrl)
                .then(image => { this.backgroundTextureImage = image; })
                .catch(() => { this.backgroundTextureImage = null; }));
        }

        this.classBackgrounds = this.classBackgroundConfigs.map(config => ({
            ...config,
            start: String(config.start ?? "").toUpperCase(),
            image: null,
        }));

        for (const background of this.classBackgrounds) {
            if (!background.imageUrl)
                continue;

            imageTasks.push(loadImage(background.imageUrl)
                .then(image => { background.image = image; })
                .catch(() => { background.image = null; }));
        }

        await Promise.all(imageTasks);
    }

    prepareData(data) {
        const rawNodes = data.nodes ?? {};
        this.bounds = {
            minX: Number.isFinite(data.min_x) ? data.min_x : -12000,
            minY: Number.isFinite(data.min_y) ? data.min_y : -12000,
            maxX: Number.isFinite(data.max_x) ? data.max_x : 12000,
            maxY: Number.isFinite(data.max_y) ? data.max_y : 12000,
        };

        for (const [key, raw] of Object.entries(rawNodes)) {
            if (key === "root" || !Number.isFinite(raw.x) || !Number.isFinite(raw.y))
                continue;

            const node = {
                key,
                id: raw.id || key,
                skill: raw.skill,
                name: raw.name || "",
                nameLower: (raw.name || "").toLowerCase(),
                stats: Array.isArray(raw.stats) ? raw.stats.map(cleanStat).filter(Boolean) : [],
                rawStatsLower: Array.isArray(raw.stats) ? raw.stats.join("\n").toLowerCase() : "",
                recipe: Array.isArray(raw.recipe) ? raw.recipe.map(formatRecipeToken) : [],
                icon: raw.icon || "",
                group: String(raw.group ?? ""),
                orbit: Number(raw.orbit ?? 0),
                x: Number(raw.x),
                y: Number(raw.y),
                out: Array.isArray(raw.out) ? raw.out : [],
                hideConnection: raw.hideConnection === true,
                isMultipleChoice: raw.isMultipleChoice === true,
                isMultipleChoiceOption: raw.isMultipleChoiceOption === true,
                isNotable: raw.isNotable === true,
                isKeystone: raw.isKeystone === true,
                isJewelSocket: raw.isJewelSocket === true,
                isMastery: raw.isMastery === true,
                isAscendancyStart: raw.isAscendancyStart === true,
                isBlighted: raw.isBlighted === true,
                ascendancyId: raw.ascendancyId || "",
                type: classifyNode(raw),
                choices: [],
            };

            this.nodes.push(node);
            this.nodesByKey.set(key, node);

            const upper = node.name.toUpperCase();
            if (upper === node.name && node.name)
                this.startNodes.set(upper, node);
        }

        for (const node of this.nodes) {
            for (const targetKey of node.out) {
                const target = this.nodesByKey.get(String(targetKey));
                if (!target || node.hideConnection || target.hideConnection)
                    continue;

                this.edges.push([node, target]);
            }

            if (node.isMultipleChoice) {
                node.choices = node.out
                    .map(key => this.nodesByKey.get(String(key)))
                    .filter(choice => choice?.isMultipleChoiceOption)
                    .map(choice => ({
                        name: choice.name || "Option",
                        stats: choice.stats,
                    }));
            }

            node.frame = this.findSkillFrame(node);
        }

        this.prepareGroups(data.groups ?? {});
    }

    prepareGroups(rawGroups) {
        const palette = [
            "52, 211, 153",
            "96, 165, 250",
            "248, 113, 113",
            "251, 191, 36",
            "192, 132, 252",
            "34, 211, 238",
        ];

        this.groups.clear();
        for (const [id, raw] of Object.entries(rawGroups)) {
            const nodes = (raw.nodes ?? [])
                .map(key => this.nodesByKey.get(String(key)))
                .filter(Boolean);

            if (nodes.length === 0 || !Number.isFinite(raw.x) || !Number.isFinite(raw.y))
                continue;

            let radius = 0;
            for (const node of nodes) {
                const dx = node.x - raw.x;
                const dy = node.y - raw.y;
                radius = Math.max(radius, Math.sqrt(dx * dx + dy * dy));
            }

            this.groups.set(String(id), {
                id: String(id),
                x: Number(raw.x),
                y: Number(raw.y),
                nodes,
                radius: Math.max(radius + 360, 500),
                color: palette[Math.abs(hashCode(String(id))) % palette.length],
            });
        }
    }

    attachEvents() {
        this.canvas.addEventListener("pointerdown", this.onPointerDown);
        this.canvas.addEventListener("pointermove", this.onPointerMove);
        this.canvas.addEventListener("pointerup", this.onPointerUp);
        this.canvas.addEventListener("pointercancel", this.onPointerUp);
        this.canvas.addEventListener("pointerleave", this.onPointerLeave);
        this.canvas.addEventListener("wheel", this.onWheel, { passive: false });
        this.canvas.addEventListener("contextmenu", this.onContextMenu);
        window.addEventListener("resize", this.onResize);

        if (typeof ResizeObserver !== "undefined") {
            this.resizeObserver = new ResizeObserver(() => this.resize());
            this.resizeObserver.observe(this.stage);
        }
    }

    resize() {
        const rect = this.measureStage();
        const width = Math.max(320, Math.floor(rect.width));
        const height = Math.max(240, Math.floor(rect.height));
        const nextRatio = window.devicePixelRatio || 1;
        const oldFitScale = this.fitScale;

        if (this.canvas.width !== Math.floor(width * nextRatio) ||
            this.canvas.height !== Math.floor(height * nextRatio) ||
            this.pixelRatio !== nextRatio) {
            this.pixelRatio = nextRatio;
            this.canvas.width = Math.floor(width * nextRatio);
            this.canvas.height = Math.floor(height * nextRatio);
            this.canvas.style.width = `${width}px`;
            this.canvas.style.height = `${height}px`;
        }

        if (this.nodes.length > 0) {
            if (!this.didInitialFit) {
                this.fitToTree();
                this.didInitialFit = true;
                return;
            }

            const wasFitted = oldFitScale > 0 && Math.abs(this.scale - oldFitScale) / oldFitScale < 0.05;
            this.computeFitScale();
            if (wasFitted)
                this.fitToTree();
        }

        this.requestRender();
    }

    setSearch(value) {
        this.search = (value || "").trim().toLowerCase();
        this.searchMatches.clear();

        if (this.search.length >= 2) {
            for (const node of this.nodes) {
                if (node.nameLower.includes(this.search) ||
                    node.rawStatsLower.includes(this.search) ||
                    node.choices.some(c => c.name.toLowerCase().includes(this.search) || c.stats.join("\n").toLowerCase().includes(this.search))) {
                    this.searchMatches.add(node.key);
                }
            }
        }

        this.requestRender();
    }

    setFilters(value) {
        this.filters = { ...this.filters, ...(value ?? {}) };
        this.requestRender();
    }

    focusStart(value) {
        if (!value) {
            this.fitToTree();
            return;
        }

        const node = this.startNodes.get(String(value).toUpperCase());
        if (!node)
            return;

        const rect = this.canvasRect();
        this.scale = Math.max(this.fitScale * 5, 0.18);
        this.offsetX = rect.width / 2 - node.x * this.scale;
        this.offsetY = rect.height / 2 - node.y * this.scale;
        this.requestRender();
    }

    fitToTree() {
        const rect = this.canvasRect();
        this.computeFitScale();
        this.scale = this.fitScale;
        this.offsetX = (rect.width - (this.bounds.minX + this.bounds.maxX) * this.scale) / 2;
        this.offsetY = (rect.height - (this.bounds.minY + this.bounds.maxY) * this.scale) / 2;
        this.requestRender();
    }

    computeFitScale() {
        const rect = this.canvasRect();
        const padding = 900;
        const width = Math.max(1, this.bounds.maxX - this.bounds.minX + padding * 2);
        const height = Math.max(1, this.bounds.maxY - this.bounds.minY + padding * 2);
        this.fitScale = Math.min(rect.width / width, rect.height / height);
    }

    resetZoom() {
        const rect = this.canvasRect();
        this.scale = Math.max(this.fitScale * 2.25, 0.07);
        this.offsetX = rect.width / 2;
        this.offsetY = rect.height / 2;
        this.requestRender();
    }

    clearSelection() {
        this.selected.clear();
        this.saveSelection();
        this.dotNet.invokeMethodAsync("OnSkillTreeSelectionChanged", 0);
        this.requestRender();
    }

    pointerDown(event) {
        this.canvas.setPointerCapture(event.pointerId);
        this.dragging = true;
        this.pointer = this.eventPoint(event);
        this.dragStart = this.pointer;
        this.lastDrag = this.pointer;
    }

    pointerMove(event) {
        const point = this.eventPoint(event);
        this.pointer = point;

        if (this.dragging && event.buttons === 1) {
            this.offsetX += point.x - this.lastDrag.x;
            this.offsetY += point.y - this.lastDrag.y;
            this.lastDrag = point;
            this.requestRender();
            this.hideTooltip();
            return;
        }

        const nextHover = this.hitTest(point.x, point.y);
        if (nextHover?.key !== this.hovered?.key) {
            this.hovered = nextHover;
            this.showTooltip(nextHover, point);
            this.requestRender();
        }
    }

    pointerUp(event) {
        const point = this.eventPoint(event);
        const moved = Math.abs(point.x - this.dragStart.x) + Math.abs(point.y - this.dragStart.y);
        const node = this.hitTest(point.x, point.y);

        if (node && moved < 4) {
            if (this.selected.has(node.key))
                this.selected.delete(node.key);
            else
                this.selected.add(node.key);

            this.saveSelection();
            this.dotNet.invokeMethodAsync("OnSkillTreeSelectionChanged", this.selected.size);
            this.showTooltip(node, point);
        }

        this.dragging = false;
        this.requestRender();
    }

    wheel(event) {
        event.preventDefault();
        const point = this.eventPoint(event);
        const before = this.screenToWorld(point.x, point.y);
        const direction = event.deltaY > 0 ? -1 : 1;
        const factor = Math.pow(1.16, direction);
        const minScale = this.fitScale * 0.65;
        const maxScale = Math.max(this.fitScale * 55, 1.2);

        this.scale = Math.min(maxScale, Math.max(minScale, this.scale * factor));
        this.offsetX = point.x - before.x * this.scale;
        this.offsetY = point.y - before.y * this.scale;
        this.requestRender();
        this.showTooltip(this.hitTest(point.x, point.y), point);
    }

    requestRender() {
        if (this.animationFrame)
            return;

        this.animationFrame = requestAnimationFrame(() => {
            this.animationFrame = 0;
            this.render();
        });
    }

    render() {
        const rect = this.canvasRect();
        const ctx = this.ctx;
        ctx.setTransform(this.pixelRatio, 0, 0, this.pixelRatio, 0, 0);
        ctx.fillStyle = "#05070b";
        ctx.fillRect(0, 0, rect.width, rect.height);
        this.drawBackgroundTexture(ctx, rect);
        this.drawClassBackgrounds(ctx, rect);
        this.drawGroupBackdrops(ctx, rect);
        this.drawEdges(ctx, rect);
        this.drawNodes(ctx, rect);
        this.drawVignette(ctx, rect);
    }

    drawBackgroundTexture(ctx, rect) {
        if (!this.backgroundTextureImage)
            return;

        if (!this.backgroundPattern)
            this.backgroundPattern = ctx.createPattern(this.backgroundTextureImage, "repeat");

        if (!this.backgroundPattern)
            return;

        ctx.save();
        ctx.globalAlpha = 0.18;
        ctx.fillStyle = this.backgroundPattern;
        ctx.fillRect(0, 0, rect.width, rect.height);
        ctx.restore();
    }

    drawClassBackgrounds(ctx, rect) {
        const detail = this.zoomDetail();
        const worldSize = 5400;

        ctx.save();
        for (const background of this.classBackgrounds) {
            if (!background.image)
                continue;

            const start = this.startNodes.get(background.start);
            if (!start)
                continue;

            const center = this.worldToScreen(
                start.x + Number(background.offsetX ?? 0),
                start.y + Number(background.offsetY ?? 0));
            const size = worldSize * this.scale;
            if (size < 40)
                continue;
            if (center.x + size / 2 < -40 || center.x - size / 2 > rect.width + 40 ||
                center.y + size / 2 < -40 || center.y - size / 2 > rect.height + 40)
                continue;

            const frameSize = Math.floor(Math.min(background.image.naturalWidth || background.image.width, background.image.naturalHeight || background.image.height) / 2);
            ctx.globalAlpha = clamp(0.24 + detail * 0.06, 0.24, 0.78);
            ctx.drawImage(
                background.image,
                0,
                0,
                frameSize,
                frameSize,
                center.x - size / 2,
                center.y - size / 2,
                size,
                size);
        }
        ctx.globalAlpha = 1;
        ctx.restore();
    }

    drawGroupBackdrops(ctx, rect) {
        const detail = this.zoomDetail();
        if (detail < 0.75)
            return;

        ctx.save();
        for (const group of this.groups.values()) {
            if (group.nodes.length < 5)
                continue;

            const center = this.worldToScreen(group.x, group.y);
            const radius = group.radius * this.scale;
            if (radius < 16 || radius > 280)
                continue;
            if (center.x + radius < -20 || center.x - radius > rect.width + 20 ||
                center.y + radius < -20 || center.y - radius > rect.height + 20)
                continue;

            const alpha = clamp((radius - 14) / 420, 0.025, 0.16);
            const gradient = ctx.createRadialGradient(center.x, center.y, radius * 0.1, center.x, center.y, radius);
            gradient.addColorStop(0, `rgba(${group.color}, ${alpha})`);
            gradient.addColorStop(0.55, `rgba(${group.color}, ${alpha * 0.34})`);
            gradient.addColorStop(1, `rgba(${group.color}, 0)`);
            ctx.fillStyle = gradient;
            ctx.beginPath();
            ctx.arc(center.x, center.y, radius, 0, Math.PI * 2);
            ctx.fill();
        }
        ctx.restore();
    }

    drawVignette(ctx, rect) {
        ctx.save();
        const gradient = ctx.createRadialGradient(
            rect.width / 2,
            rect.height / 2,
            Math.min(rect.width, rect.height) * 0.2,
            rect.width / 2,
            rect.height / 2,
            Math.max(rect.width, rect.height) * 0.62);
        gradient.addColorStop(0, "rgba(0, 0, 0, 0)");
        gradient.addColorStop(1, "rgba(0, 0, 0, 0.35)");
        ctx.fillStyle = gradient;
        ctx.fillRect(0, 0, rect.width, rect.height);
        ctx.restore();
    }

    drawEdges(ctx, rect) {
        ctx.save();
        ctx.lineCap = "round";
        const detail = this.zoomDetail();
        const baseAlpha = clamp(0.12 + Math.log2(Math.max(1, detail)) * 0.05, 0.12, 0.34);

        for (const [from, to] of this.edges) {
            if (!this.isVisibleNode(from) || !this.isVisibleNode(to))
                continue;

            const a = this.worldToScreen(from.x, from.y);
            const b = this.worldToScreen(to.x, to.y);
            if (!lineTouchesRect(a, b, rect))
                continue;

            const selectedEdge = this.selected.has(from.key) && this.selected.has(to.key);
            const matchEdge = this.searchMatches.has(from.key) || this.searchMatches.has(to.key);
            ctx.strokeStyle = selectedEdge
                ? "rgba(245, 158, 11, 0.72)"
                : matchEdge
                    ? "rgba(147, 197, 253, 0.65)"
                    : `rgba(136, 123, 83, ${baseAlpha})`;
            ctx.lineWidth = selectedEdge || matchEdge ? 1.7 : clamp(0.6 + detail * 0.06, 0.65, 1.15);
            this.drawConnector(ctx, from, to, a, b, detail, selectedEdge, matchEdge);
        }

        ctx.restore();
    }

    drawConnector(ctx, from, to, a, b, detail, selectedEdge, matchEdge) {
        const group = from.group && from.group === to.group ? this.groups.get(from.group) : null;
        if (group && from.orbit > 0 && from.orbit === to.orbit && detail > 0.45) {
            const center = this.worldToScreen(group.x, group.y);
            const r1 = Math.hypot(a.x - center.x, a.y - center.y);
            const r2 = Math.hypot(b.x - center.x, b.y - center.y);
            const radius = (r1 + r2) / 2;
            if (radius > 8 && radius < 420) {
                const startAngle = Math.atan2(a.y - center.y, a.x - center.x);
                const endAngle = Math.atan2(b.y - center.y, b.x - center.x);
                const delta = normalizeAngle(endAngle - startAngle);
                ctx.beginPath();
                ctx.arc(center.x, center.y, radius, startAngle, startAngle + delta, delta < 0);
                ctx.stroke();
                return;
            }
        }

        if (this.drawLineSprite(ctx, a, b, detail, selectedEdge, matchEdge))
            return;

        ctx.beginPath();
        ctx.moveTo(a.x, a.y);
        ctx.lineTo(b.x, b.y);
        ctx.stroke();
    }

    drawLineSprite(ctx, a, b, detail, selectedEdge, matchEdge) {
        if (!this.lineAtlasImage || this.lineFrames.size === 0 || detail < 0.72)
            return false;

        const dx = b.x - a.x;
        const dy = b.y - a.y;
        const length = Math.sqrt(dx * dx + dy * dy);
        if (length < 7 || length > 1400)
            return false;

        const key = selectedEdge || matchEdge ? "line:LineConnectorActive" : "line:LineConnectorNormal";
        const entry = this.lineFrames.get(key);
        if (!entry?.frame)
            return false;

        const frame = entry.frame;
        const thickness = selectedEdge || matchEdge
            ? clamp(3 + detail * 0.5, 3, 7)
            : clamp(2 + detail * 0.35, 2, 5);

        ctx.save();
        ctx.translate(a.x, a.y);
        ctx.rotate(Math.atan2(dy, dx));
        ctx.globalAlpha = selectedEdge || matchEdge ? 0.9 : clamp(0.35 + detail * 0.06, 0.35, 0.62);
        ctx.drawImage(
            this.lineAtlasImage,
            frame.x,
            frame.y,
            frame.w,
            frame.h,
            0,
            -thickness / 2,
            length,
            thickness);
        ctx.restore();
        return true;
    }

    drawNodes(ctx, rect) {
        const detail = this.zoomDetail();

        ctx.save();
        this.drawNodePass(ctx, rect, detail, node => node.type === "hidden" || node.type === "small" || node.type === "attribute");
        this.drawNodePass(ctx, rect, detail, node => node.type !== "hidden" && node.type !== "small" && node.type !== "attribute");
        ctx.restore();
    }

    drawNodePass(ctx, rect, detail, predicate) {
        for (const node of this.nodes) {
            if (!this.isVisibleNode(node))
                continue;
            if (!predicate(node))
                continue;
            if (node.type === "hidden" && detail < 5)
                continue;

            const p = this.worldToScreen(node.x, node.y);
            if (p.x < -24 || p.x > rect.width + 24 || p.y < -24 || p.y > rect.height + 24)
                continue;

            const size = this.nodeScreenSize(node, detail);
            if (this.shouldDrawAsPoint(node, size, detail)) {
                this.drawTinyNode(ctx, node, p, size);
                continue;
            }

            const selected = this.selected.has(node.key);
            const hovered = this.hovered?.key === node.key;
            const matched = this.searchMatches.has(node.key);
            const radius = size / 2;

            if (selected || matched || hovered) {
                ctx.beginPath();
                ctx.arc(p.x, p.y, radius + (selected || matched ? 4 : 2), 0, Math.PI * 2);
                ctx.fillStyle = selected
                    ? "rgba(245, 158, 11, 0.28)"
                    : matched
                        ? "rgba(96, 165, 250, 0.28)"
                        : "rgba(244, 244, 245, 0.14)";
                ctx.fill();
            }

            if (node.frame && this.skillAtlasImage) {
                this.drawSpriteNode(ctx, node, p, size, detail);
            } else {
                this.drawFallbackNode(ctx, node, p, radius, detail);
            }

            if (node.recipe.length > 0 && (detail > 4 || this.filters.anointableOnly || matched || hovered)) {
                ctx.beginPath();
                ctx.arc(p.x, p.y, radius + 2.2, 0, Math.PI * 2);
                ctx.strokeStyle = "rgba(34, 197, 94, 0.72)";
                ctx.lineWidth = 1;
                ctx.stroke();
            }
        }
    }

    drawTinyNode(ctx, node, p, size) {
        const colors = nodeColors[node.type] ?? nodeColors.small;
        ctx.beginPath();
        ctx.arc(p.x, p.y, Math.max(0.8, size / 2), 0, Math.PI * 2);
        ctx.fillStyle = colors[0];
        ctx.globalAlpha = node.recipe.length > 0 ? 0.85 : 0.55;
        ctx.fill();
        ctx.globalAlpha = 1;
    }

    drawSpriteNode(ctx, node, p, size, detail) {
        const frame = node.frame.frame;
        const selected = this.selected.has(node.key);
        const matched = this.searchMatches.has(node.key);

        this.drawNodeFrame(ctx, node, p, size, selected, matched);

        ctx.drawImage(
            this.skillAtlasImage,
            frame.x,
            frame.y,
            frame.w,
            frame.h,
            p.x - size / 2,
            p.y - size / 2,
            size,
            size);

        if (selected || matched) {
            ctx.beginPath();
            ctx.arc(p.x, p.y, size / 2 + 1.5, 0, Math.PI * 2);
            ctx.strokeStyle = selected ? "#f59e0b" : "#93c5fd";
            ctx.lineWidth = 1.4;
            ctx.stroke();
        }
    }

    drawNodeFrame(ctx, node, p, iconSize, selected, matched) {
        if (!this.frameAtlasImage || this.frameFrames.size === 0 || node.type === "class" || node.type === "hidden")
            return;

        const frameKey = this.nodeFrameKey(node, selected || matched);
        if (!frameKey)
            return;

        const entry = this.frameFrames.get(frameKey);
        if (!entry?.frame)
            return;

        const sourceIconSize = node.frame?.frame?.w || iconSize;
        const frame = entry.frame;
        const destinationSize = Math.max(iconSize + 4, iconSize * (frame.w / sourceIconSize));

        ctx.drawImage(
            this.frameAtlasImage,
            frame.x,
            frame.y,
            frame.w,
            frame.h,
            p.x - destinationSize / 2,
            p.y - destinationSize / 2,
            destinationSize,
            destinationSize);
    }

    nodeFrameKey(node, active) {
        if (node.isKeystone || node.type === "keystone")
            return active ? "frame:KeystoneFrameAllocated" : "frame:KeystoneFrameUnallocated";

        if (node.isJewelSocket || node.type === "jewel")
            return active ? "frame:JewelFrameAllocated" : "frame:JewelFrameUnallocated";

        if (node.type === "ascendancy") {
            if (node.isAscendancyStart)
                return "frame:AscendancyStartNode";
            if (node.isNotable)
                return active ? "frame:AscendancyFrameNotableAllocated" : "frame:AscendancyFrameNotableUnallocated";
            return active ? "frame:AscendancyFrameNormalAllocated" : "frame:AscendancyFrameNormalUnallocated";
        }

        if (node.isBlighted)
            return active ? "frame:BlightedNotableFrameAllocated" : "frame:BlightedNotableFrameUnallocated";

        if (node.isNotable || node.type === "notable")
            return active ? "frame:NotableFrameAllocated" : "frame:NotableFrameUnallocated";

        if (node.isMastery || node.type === "mastery")
            return active ? "frame:PSSkillFrameActive" : "frame:PSSkillFrame";

        return active ? "frame:PSSkillFrameActive" : "frame:PSSkillFrame";
    }

    drawFallbackNode(ctx, node, p, radius, detail) {
        const colors = nodeColors[node.type] ?? nodeColors.small;
        ctx.beginPath();
        ctx.arc(p.x, p.y, radius, 0, Math.PI * 2);
        ctx.fillStyle = colors[0];
        ctx.globalAlpha = detail < 2 && (node.type === "small" || node.type === "attribute") ? 0.75 : 1;
        ctx.fill();
        ctx.globalAlpha = 1;
        ctx.lineWidth = 0.8;
        ctx.strokeStyle = "rgba(244, 244, 245, 0.24)";
        ctx.stroke();
    }

    hitTest(x, y) {
        const detail = this.zoomDetail();

        for (let i = this.nodes.length - 1; i >= 0; i--) {
            const node = this.nodes[i];
            if (!this.isVisibleNode(node))
                continue;

            const p = this.worldToScreen(node.x, node.y);
            const radius = Math.max(5, this.nodeScreenSize(node, detail) / 2 + 3);
            const dx = x - p.x;
            const dy = y - p.y;
            if (dx * dx + dy * dy <= radius * radius)
                return node;
        }

        return null;
    }

    isVisibleNode(node) {
        if (this.filters.anointableOnly && node.recipe.length === 0)
            return false;

        if (!this.filters.showSmallNodes && node.type === "small")
            return false;

        if (!this.filters.showAscendancies && node.type === "ascendancy")
            return false;

        if (!this.filters.showMasteries && node.type === "mastery")
            return false;

        if (!this.filters.showJewelSockets && node.type === "jewel")
            return false;

        return true;
    }

    shouldDrawAsPoint(node, size, detail) {
        if (this.selected.has(node.key) || this.searchMatches.has(node.key) || this.hovered?.key === node.key)
            return false;

        if (!node.frame || !this.skillAtlasImage)
            return size < 5;

        if (node.type === "small" || node.type === "attribute" || node.type === "hidden")
            return detail < 1.65 || size < 5;

        return size < 4;
    }

    zoomDetail() {
        return this.scale / Math.max(this.fitScale, 0.0001);
    }

    nodeScreenSize(node, detail) {
        const [min, max] = nodeSizes[node.type] ?? nodeSizes.small;
        const t = clamp(Math.log2(Math.max(1, detail)) / 4, 0, 1);
        const size = min + (max - min) * t;

        if (this.searchMatches.has(node.key) || this.selected.has(node.key))
            return Math.max(size, max * 0.62);

        if (this.hovered?.key === node.key)
            return Math.max(size, max * 0.7);

        return size;
    }

    findSkillFrame(node) {
        if (!node.icon || this.skillFrames.size === 0)
            return null;

        const candidates = node.type === "keystone"
            ? [`keystoneActive:${node.icon}`, `notableActive:${node.icon}`, `normalActive:${node.icon}`]
            : node.type === "notable" || node.type === "ascendancy"
                ? [`notableActive:${node.icon}`, `normalActive:${node.icon}`, `keystoneActive:${node.icon}`]
                : [`normalActive:${node.icon}`, `notableActive:${node.icon}`, `keystoneActive:${node.icon}`];

        for (const key of candidates) {
            const frame = this.skillFrames.get(key);
            if (frame)
                return frame;
        }

        return null;
    }

    showTooltip(node, point) {
        if (!node) {
            this.hideTooltip();
            return;
        }

        this.hovered = node;
        const rect = this.canvasRect();
        const maxX = Math.max(12, rect.width - 360);
        const maxY = Math.max(12, rect.height - 260);
        const x = Math.max(12, Math.min(maxX, point.x + 16));
        const y = Math.max(12, Math.min(maxY, point.y + 16));

        this.dotNet.invokeMethodAsync("OnSkillTreeTooltip", {
            visible: true,
            x,
            y,
            id: node.id,
            name: node.name || "Passive Skill",
            type: displayType(node),
            isSelected: this.selected.has(node.key),
            stats: node.stats,
            recipe: node.recipe,
            choices: node.choices,
        });
        this.tooltipVisible = true;
    }

    hideTooltip() {
        if (!this.tooltipVisible && !this.hovered)
            return;

        this.hovered = null;
        this.tooltipVisible = false;
        this.dotNet.invokeMethodAsync("OnSkillTreeTooltip", null);
    }

    canvasRect() {
        const rect = this.measureStage();
        return { width: Math.max(1, rect.width), height: Math.max(1, rect.height) };
    }

    measureStage() {
        const rect = this.stage.getBoundingClientRect();
        if (rect.width > 0 && rect.height > 0)
            return rect;

        return this.canvas.getBoundingClientRect();
    }

    eventPoint(event) {
        const rect = this.canvas.getBoundingClientRect();
        return {
            x: event.clientX - rect.left,
            y: event.clientY - rect.top,
        };
    }

    worldToScreen(x, y) {
        return {
            x: x * this.scale + this.offsetX,
            y: y * this.scale + this.offsetY,
        };
    }

    screenToWorld(x, y) {
        return {
            x: (x - this.offsetX) / this.scale,
            y: (y - this.offsetY) / this.scale,
        };
    }

    loadSelection() {
        try {
            const raw = window.localStorage.getItem(this.storageKey);
            const keys = raw ? JSON.parse(raw) : [];
            this.selected = new Set(Array.isArray(keys) ? keys.filter(key => this.nodesByKey.has(key)) : []);
        } catch {
            this.selected = new Set();
        }
    }

    saveSelection() {
        try {
            window.localStorage.setItem(this.storageKey, JSON.stringify([...this.selected]));
        } catch {
            // Storage failures should not break the viewer.
        }
    }

    dispose() {
        if (this.animationFrame)
            cancelAnimationFrame(this.animationFrame);

        this.resizeObserver?.disconnect();
        this.canvas.removeEventListener("pointerdown", this.onPointerDown);
        this.canvas.removeEventListener("pointermove", this.onPointerMove);
        this.canvas.removeEventListener("pointerup", this.onPointerUp);
        this.canvas.removeEventListener("pointercancel", this.onPointerUp);
        this.canvas.removeEventListener("pointerleave", this.onPointerLeave);
        this.canvas.removeEventListener("wheel", this.onWheel);
        this.canvas.removeEventListener("contextmenu", this.onContextMenu);
        window.removeEventListener("resize", this.onResize);
    }
}

function classifyNode(raw) {
    const name = raw.name || "";
    if (name && name.toUpperCase() === name)
        return "class";
    if (raw.isKeystone)
        return "keystone";
    if (raw.isJewelSocket)
        return "jewel";
    if (raw.isMastery)
        return "mastery";
    if (raw.isAscendancyStart || raw.ascendancyId)
        return "ascendancy";
    if (raw.isNotable)
        return "notable";
    if (raw.isGenericAttribute)
        return "attribute";
    if (!raw.name && (!raw.stats || raw.stats.length === 0))
        return "hidden";
    return "small";
}

function displayType(node) {
    if (node.isMultipleChoice)
        return "Choice";

    switch (node.type) {
        case "class": return "Start";
        case "keystone": return "Keystone";
        case "jewel": return "Jewel Socket";
        case "mastery": return "Mastery";
        case "ascendancy": return "Ascendancy";
        case "notable": return "Notable";
        case "attribute": return "Attribute";
        default: return "Passive";
    }
}

function cleanStat(value) {
    return String(value ?? "")
        .replace(/\[([^\]|]+)\|([^\]]+)\]/g, "$2")
        .replace(/\[([^\]]+)\]/g, "$1")
        .replace(/<[^>]+>/g, "")
        .replace(/[{}]/g, "")
        .replace(/\s+/g, " ")
        .trim();
}

function formatRecipeToken(value) {
    return String(value ?? "")
        .replace(/^ConcentratedLiquid/, "Concentrated Liquid ")
        .replace(/^DilutedLiquid/, "Diluted Liquid ")
        .replace(/^Liquid/, "Liquid ")
        .replace(/([a-z])([A-Z])/g, "$1 $2")
        .trim();
}

function loadImage(url) {
    return new Promise((resolve, reject) => {
        const image = new Image();
        image.onload = async () => {
            try {
                if (image.decode)
                    await image.decode();
            } catch {
                // Some WebView versions reject decode after load; the image is still usable.
            }

            resolve(image);
        };
        image.onerror = () => reject(new Error(`Failed to load image ${url}`));
        image.src = url;
    });
}

async function loadAtlas(imageUrl, metaUrl, fetchJson) {
    const [meta, image] = await Promise.all([
        fetchJson(metaUrl),
        loadImage(imageUrl),
    ]);

    return {
        image,
        frames: new Map(Object.entries(meta.frames ?? {})),
    };
}

function lineTouchesRect(a, b, rect) {
    const minX = Math.min(a.x, b.x);
    const maxX = Math.max(a.x, b.x);
    const minY = Math.min(a.y, b.y);
    const maxY = Math.max(a.y, b.y);
    return maxX >= -20 && minX <= rect.width + 20 && maxY >= -20 && minY <= rect.height + 20;
}

function normalizeAngle(value) {
    let angle = value;
    while (angle > Math.PI)
        angle -= Math.PI * 2;
    while (angle < -Math.PI)
        angle += Math.PI * 2;
    return angle;
}

function hashCode(value) {
    let hash = 0;
    for (let i = 0; i < value.length; i++)
        hash = ((hash << 5) - hash + value.charCodeAt(i)) | 0;
    return hash;
}

function clamp(value, min, max) {
    return Math.min(max, Math.max(min, value));
}
