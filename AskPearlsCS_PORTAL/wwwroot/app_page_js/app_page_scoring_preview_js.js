
(function () {
    "use strict";

    const root = Array.from(
        document.querySelectorAll(".sp-page")
    ).pop();

    if (!root || root.dataset.initialized === "true")
        return;

    root.dataset.initialized = "true";

    console.info(
        "[AskPearls Scoring] priority-preview-v5 loaded"
    );

    const $ = id => root.querySelector("#" + id);

    const MAX = 50;
    const NO_PRIORITY = 2147483647;

    const esc = v => String(v ?? "").replace(
        /[&<>"']/g,
        c => ({
            "&": "&amp;",
            "<": "&lt;",
            ">": "&gt;",
            '"': "&quot;",
            "'": "&#39;"
        }[ c ])
    );

    const opt = (v, t) =>
        `<option value="${ esc(v) }">${ esc(t) }</option>`;

    let widgets = [];
    let qs = [];
    let rs = [];
    let ruleGroups = [];

    let matrix = new Map();
    let allowed = new Set();
    let invalidConditions = [];
    let answers = new Map();

    let snapshot = null;
    let key = "";
    let dirty = false;
    let busy = false;
    let seq = 0;

    const cell = (q, a, r) =>
        JSON.stringify([ q, a, r ]);

    const points = (q, a, r) =>
        matrix.get(cell(q, a, r)) ?? 0;

    const eligible = (q, a, r) =>
        allowed.has(cell(q, a, r));

    const fold = v =>
        String(v ?? "").toUpperCase();

    const compareKey = (a, b) =>
        fold(a) < fold(b) ? -1 :
            fold(a) > fold(b) ? 1 : 0;

    // =====================================================
    // DECISION RULE GROUP PRIORITY
    // Mirrors the BLL DecisionEngine ranking behavior.
    // =====================================================

    function matchedPriority (
        recommendationId,
        score,
        groups,
        submitted
    ) {
        if (score <= 0)
            return NO_PRIORITY;

        let priority = NO_PRIORITY;

        const selected = new Map(
            [ ...submitted ].map(([ q, a ]) => [
                fold(q),
                fold(a)
            ])
        );

        for (const rule of groups) {

            if (
                rule.status !== "active" ||
                fold(rule.recommendationKey) !==
                fold(recommendationId)
            ) {
                continue;
            }

            const conditions = rule.conditions;

            if (
                !Array.isArray(conditions) ||
                !conditions.length ||
                conditions.some(c =>
                    !String(c.questionKey ?? "").trim() ||
                    !String(c.answerKey ?? "").trim()
                )
            ) {
                continue;
            }

            const matches = conditions.filter(c =>
                selected.has(fold(c.questionKey)) &&
                selected.get(fold(c.questionKey)) ===
                fold(c.answerKey)
            ).length;

            const logic = rule.conditionLogic;

            const matched = logic === "all"
                ? matches === conditions.length
                : logic === "any" && matches > 0;

            if (!matched)
                continue;

            const p = Number(rule.priority);

            const validPriority =
                Number.isInteger(p) &&
                    p >= 1 &&
                    p <= 999
                    ? p
                    : 1;

            priority = Math.min(
                priority,
                validPriority
            );
        }

        return priority;
    }

    // =====================================================
    // API REQUESTS
    // =====================================================

    function alert (msg, type = "info") {
        $("spPageAlert").className = msg ? "alert alert-" + type : "alert d-none";
        $("spPageAlert").textContent = msg;
    }

    async function request (path, body) {

        const headers = {
            Accept: "application/json"
        };

        if (body) {

            const token = root.querySelector(
                'input[name="__RequestVerificationToken"]'
            )?.value;

            if (!token) {
                throw Error(
                    "Missing security token. Reload the dashboard."
                );
            }

            headers.RequestVerificationToken = token;
            headers[ "Content-Type" ] = "application/json";
        }

        const res = await fetch("/Widget/Api" + path, {
            method: body ? "PUT" : "GET",
            headers,
            credentials: "same-origin",
            cache: "no-store",
            body: body ? JSON.stringify(body) : undefined
        });

        const data = await res.json().catch(() => ({}));

        if (!res.ok || data.success === false) {
            throw Error(
                data.message ||
                `Request failed (${ res.status })`
            );
        }

        return data.data ?? data;
    }

    const path = (k, s) =>
        "/widgets/" +
        encodeURIComponent(k) +
        "/draft/" + s;

    // =====================================================
    // SCORING VALIDATION
    // =====================================================

    function valid () {

        return invalidConditions.length === 0 &&
            qs.length > 0 &&
            rs.length > 0 &&
            qs.every(q =>
                q.answers.every(a =>
                    rs.every(r => {

                        const p = points(
                            q.id,
                            a.id,
                            r.id
                        );

                        return Number.isInteger(p) &&
                            p >= 0 &&
                            p <= MAX &&
                            (
                                p === 0 ||
                                eligible(q.id, a.id, r.id)
                            );

                    }) &&
                    rs.reduce(
                        (sum, r) =>
                            sum + points(q.id, a.id, r.id),
                        0
                    ) === MAX
                )
            );
    }

    function status () {

        const q = qs.find(
            x => x.id === $("spEditQuestion").value
        );

        const a = $("spEditAnswer").value;

        const vals = q
            ? rs.map(r => points(q.id, a, r.id))
            : [];

        const total = vals.every(Number.isInteger)
            ? vals.reduce((s, n) => s + n, 0)
            : NaN;

        $("spAllocationTotal").textContent =
            `${ Number.isFinite(total) ? total : "—" } / 50`;

        const hasMatchingRule = q && rs.some(r => eligible(q.id, a, r.id));
        $("spAllocationStatus").textContent =
            !hasMatchingRule
                ? "Add an active decision rule for this answer"
                : total === 50
                    ? "Valid total"
                    : "Allocate exactly 50 points";

        const bar = $("spAllocationBar");

        bar.style.width =
            Math.max(
                0,
                Math.min(100, (total || 0) * 2)
            ) + "%";

        const over = total > MAX;

        bar.classList.toggle("invalid", over);

        bar.style.setProperty(
            "background-image", "none", "important"
        );

        bar.style.setProperty(
            "background-color",
            over ? "#dc3545" : "#0da88b",
            "important"
        );

        bar.style.setProperty(
            "box-shadow", "none", "important"
        );

        bar.dataset.overLimit = String(over);

        $("spAllocationTotal").style.setProperty(
            "color", over ? "#ff6575" : "", "important"
        );

        $("spAllocationStatus").style.setProperty(
            "color", over ? "#ff6575" : "", "important"
        );

        $("spAllocationTotal").classList.toggle(
            "text-danger", over
        );

        $("spAllocationStatus").classList.toggle(
            "text-danger", over
        );

        $("spSaveDraft").disabled =
            busy || !dirty || !valid() || !snapshot;

        $("spSaveStatus").textContent = busy
            ? "Saving…"
            : invalidConditions.length || uncoveredAnswers().length
                ? "Complete decision rules before saving"
                : dirty
                    ? "Unsaved changes"
                    : "Saved";
    }

    function uncoveredAnswers () {
        return qs.flatMap(q => q.answers
            .filter(a => !rs.some(r => eligible(q.id, a.id, r.id)))
            .map(a => ({ question: q.text, answer: a.text })));
    }

    // =====================================================
    // DEFAULT ALLOCATIONS
    // =====================================================

    function defaults () {

        matrix.clear();

        for (const q of qs) {
            for (const a of q.answers) {

                const matches = rs.filter(
                    r => eligible(q.id, a.id, r.id)
                );

                matches.forEach((r, i) => {

                    matrix.set(
                        cell(q.id, a.id, r.id),
                        Math.floor(MAX / matches.length) +
                        (i < MAX % matches.length ? 1 : 0)
                    );
                });
            }
        }

        dirty = true;
    }

    // =====================================================
    // ALLOCATION EDITOR
    // =====================================================

    function editor () {

        const q = qs.find(
            x => x.id === $("spEditQuestion").value
        );

        const a = $("spEditAnswer").value;

        if (!q)
            return;

        $("spAllocationEditor").innerHTML = rs.map(
            (r, i) => `
                <div class="col-12 col-md-4">
                    <div class="sp-allocation-card">

                        <label for="spPoint${ i }">
                            ${ esc(r.name) }
                        </label>

                        <input
                            id="spPoint${ i }"
                            class="form-control"
                            type="number"
                            min="0"
                            max="50"
                            step="1"
                            value="${ esc(points(q.id, a, r.id)) }"
                            ${ eligible(q.id, a, r.id) ? "" : "disabled" }
                        >

                        <small>
                            ${ eligible(q.id, a, r.id)
                    ? "Matching condition"
                    : "No matching condition" }
                        </small>

                    </div>
                </div>
            `
        ).join("");

        rs.forEach((r, i) => {

            $("spPoint" + i).addEventListener(
                "input",
                e => {

                    const v = e.target.value;

                    matrix.set(
                        cell(q.id, a, r.id),
                        v === "" ? NaN : Number(v)
                    );

                    dirty = true;

                    status();
                    results();
                }
            );
        });

        status();
        window.AskPearlsListPager?.sync($("spAllocationEditor"), {
            rows: ":scope > div:has(.sp-allocation-card)", label: "Allocations",
            context: JSON.stringify([$("spWidgetSelect").value,q.id,a])
        });
    }

    function editAnswers () {

        const q = qs.find(
            x => x.id === $("spEditQuestion").value
        );

        $("spEditAnswer").innerHTML = q
            ? q.answers.map(a => opt(a.id, a.text)).join("")
            : "";

        editor();
    }

    // =====================================================
    // VISITOR SIMULATION
    // =====================================================

    function visitor () {

        $("spVisitorAnswers").innerHTML = qs.map(
            (q, i) => `
                <div class="col-md-4">

                    <label for="spVisitor${ i }">
                        ${ esc(q.text) }
                    </label>

                    <select
                        class="form-select"
                        id="spVisitor${ i }">

                        ${ q.answers.map(
                a => opt(a.id, a.text)
            ).join("") }

                    </select>

                </div>
            `
        ).join("");

        qs.forEach((q, i) => {

            const el = $("spVisitor" + i);

            el.value = answers.get(q.id);

            el.onchange = () => {

                answers.set(q.id, el.value);

                results();
            };
        });
        window.AskPearlsListPager?.sync($("spVisitorAnswers"), {rows: ":scope > div", label: "Questions", context: $("spWidgetSelect").value});
    }

    // =====================================================
    // RANKED RECOMMENDATIONS
    // Score -> Matched Priority -> Recommendation Key
    // =====================================================

    function results () {

        const ok = valid();

        $("spRankingEmpty").hidden = ok;

        for (const id of [
            "spRanking",
            "spBreakdownHead",
            "spBreakdown",
            "spBreakdownFooter"
        ]) {
            $(id).innerHTML = "";
        }

        if (!ok) {
            window.AskPearlsListPager?.suspend($("spRanking"));
            window.AskPearlsListPager?.suspend($("spBreakdown"));
            return;
        }

        const max = qs.length * MAX;

        const score = r => qs.reduce(
            (sum, q) =>
                sum + points(
                    q.id,
                    answers.get(q.id),
                    r.id
                ),
            0
        );

        const ranked = rs.map(r => {

            const value = score(r);

            return {
                ...r,
                score: value,
                priority: matchedPriority(
                    r.id,
                    value,
                    ruleGroups,
                    answers
                )
            };

        }).sort((a, b) =>

            b.score - a.score ||

            a.priority - b.priority ||

            compareKey(a.id, b.id)
        );

        $("spRanking").innerHTML = ranked.map(
            (r, i) => `
                <div class="sp-result">

                    <div class="sp-result-top">

                        <strong>
                            ${ i + 1 }. ${ esc(r.name) }
                        </strong>

                        <span>
                            ${ r.score } / ${ max }
                            (${ Math.round(r.score / max * 100) }%)
                        </span>

                    </div>

                    <div class="sp-match-track">
                        <div style="width:${ r.score / max * 100 }%">
                        </div>
                    </div>

                </div>
            `
        ).join("");

        $("spBreakdownHead").innerHTML =
            "<tr><th>Selected answer</th>" +
            rs.map(r => `
                <th>${ esc(r.name) }</th>
            `).join("") +
            "</tr>";

        $("spBreakdown").innerHTML = qs.map(q => `
            <tr>

                <td>
                    ${ esc(q.text) } —
                    ${ esc(q.answers.find(
            a => a.id === answers.get(q.id)
        )?.text) }
                </td>

                ${ rs.map(r => `
                    <td>
                        ${ points(
            q.id,
            answers.get(q.id),
            r.id
        ) }
                    </td>
                `).join("") }

            </tr>
        `).join("");

        $("spBreakdownFooter").innerHTML =
            "<tr><th>Total</th>" +
            rs.map(r => `
                <td>${ score(r) } / ${ max }</td>
            `).join("") +
            "</tr>";
        const widgetContext = $("spWidgetSelect").value;
        window.AskPearlsListPager?.sync($("spRanking"), {rows: ":scope > .sp-result", label: "Recommendations", context: widgetContext});
        const breakdown = $("spBreakdown");
        window.AskPearlsListPager?.sync(breakdown, {rows: ":scope > tr", anchor: breakdown.closest(".table-responsive"), label: "Answers", context: widgetContext});
    }

    // =====================================================
    // LOAD WIDGET DRAFT
    // =====================================================

    async function load () {

        const next = $("spWidgetSelect").value;

        if (
            dirty &&
            !window.confirm(
                "Discard unsaved scoring changes?"
            )
        ) {
            $("spWidgetSelect").value = key;
            return;
        }

        const n = ++seq;

        key = next;
        dirty = false;
        snapshot = null;

        $("spWorkspace").hidden = true;
        $("spWidgetVersion").textContent = "—";
        $("spWidgetMessage").textContent = "";
        invalidConditions = [];

        if (!key) {
            alert("");
            return;
        }

        window.AskPearlsWidgetVersion?.update(
            "spWidgetVersion",
            widgets.find(w => w.publicKey === next)
        );

        alert("Loading widget scoring…");

        try {

            const [ q, r, d, s ] = await Promise.all(
                [
                    "questions",
                    "recommendations",
                    "rules",
                    "scoring"
                ].map(x => request(path(next, x)))
            );

            if (n !== seq || !root.isConnected)
                return;

            if ([ q, r, d ].some(x =>
                String(x.versionNumber) !==
                String(s.versionNumber) ||
                x.usedLiveFallback === true
            )) {
                throw Error(
                    "Draft versions do not match. " +
                    "Save questions, recommendations " +
                    "and rules in the same draft first."
                );
            }

            const rules = (d.rules ?? []).filter(
                x => x.status === "active"
            );

            // Preserve complete rule groups for simulation.

            ruleGroups = rules;

            rs = (r.items ?? [])
                .filter(x => x.active === true)
                .map(x => ({
                    id: String(x.key ?? ""),
                    name: x.name
                }));

            if (!rs.length) {
                alert("No active recommendations. Add or activate at least one item in Recommendation Items, then return to Scoring & Preview.", "warning");
                return;
            }

            if (
                rs.some(x => !x.id) ||
                new Set(rs.map(x => x.id)).size !== rs.length
            ) {
                throw Error("Invalid active recommendations.");
            }

            allowed = new Set();

            qs = (q.questions ?? []).map(x => {

                const id = String(x.key ?? "");

                if (!id)
                    throw Error("Missing question key.");

                return {

                    id,

                    text: x.text,

                    // Use the persisted answer keys returned by the draft API.
                    // The positional fallback supports older API versions
                    // and matches the keys generated for new questions.
                    answers: (x.options ?? []).map((o, index) => ({
                        id: String(x.optionKeys?.[index] ?? `option_${ index + 1 }`),
                        text: typeof o === "string" ? o : o.text
                    }))
                };
            });

            if (!qs.length) {
                alert("No saved questions. Add questions and answers in Questions & Answers, then return to Scoring & Preview.", "warning");
                return;
            }

            if (
                new Set(qs.map(q => q.id)).size !== qs.length ||
                qs.some(q =>
                    q.answers.length < 2 ||
                    q.answers.some(a => !a.id.trim() || !String(a.text ?? "").trim()) ||
                    new Set(
                        q.answers.map(a => a.id)
                    ).size !== q.answers.length
                )
            ) {
                throw Error("Invalid question or answer keys.");
            }

            // Validate each active rule against the current draft. Text is
            // display metadata, never the identifier; if present but obsolete,
            // do not attach points to a potentially changed answer.
            for (const rule of rules) {
                const rec = rs.find(r => r.id === rule.recommendationKey);
                if (!rec) continue;
                const conditions = Array.isArray(rule.conditions) ? rule.conditions : [];
                if (!conditions.length) {
                    invalidConditions.push(rule.name || rule.key || rec.name);
                    continue;
                }
                const resolved = conditions.map(c => {
                    const q = qs.find(q => q.id === c.questionKey);
                    const a = q?.answers.find(a => a.id === c.answerKey);
                    if (!a || (c.answerText && String(c.answerText).trim() !== String(a.text).trim())) return null;
                    return { q, a };
                });
                if (resolved.some(x => !x)) {
                    invalidConditions.push(rule.name || rule.key || rec.name);
                    continue;
                }
                for (const { q, a } of resolved) {
                    allowed.add(cell(q.id, a.id, rec.id));
                }
            }

            snapshot = s;

            matrix = new Map();

            if (!Array.isArray(s.allocations)) {
                throw Error("Invalid scoring response.");
            }

            if (s.allocations.length) {

                for (const a of s.allocations) {

                    const k = cell(
                        a.questionKey,
                        a.answerKey,
                        a.recommendationKey
                    );

                    if (
                        matrix.has(k) ||

                        !qs.some(q =>
                            q.id === a.questionKey &&
                            q.answers.some(
                                x => x.id === a.answerKey
                            )
                        ) ||

                        !rs.some(
                            r => r.id === a.recommendationKey
                        )
                    ) {
                        throw Error(
                            "Saved scoring contains obsolete " +
                            "or duplicate keys. Review rules."
                        );
                    }

                    matrix.set(k, a.points);
                }

                dirty = false;

            } else {

                defaults();
                if (invalidConditions.length || uncoveredAnswers().length)
                    dirty = false;
            }

            answers = new Map(
                qs.map(q => [ q.id, q.answers[ 0 ].id ])
            );

            $("spQuestionCount").textContent = qs.length;
            $("spMaximum").textContent = qs.length * MAX;

            $("spEditQuestion").innerHTML = qs.map(
                q => opt(q.id, q.text)
            ).join("");

            window.AskPearlsWidgetVersion?.update(
                "spWidgetVersion",
                widgets.find(w => w.publicKey === next)
            );

            $("spWidgetMessage").textContent =
                qs.length + " questions · " +
                rs.length + " recommendations";

            $("spWorkspace").hidden = false;

            editAnswers();
            visitor();
            results();

            const missing = uncoveredAnswers();
            if (invalidConditions.length || missing.length) {
                const details = [];
                if (invalidConditions.length) {
                    details.push(invalidConditions.length + " active rule(s) contain outdated or invalid answer references. Review these in Decision Rules: " +
                        invalidConditions.slice(0, 3).join("; ") + (invalidConditions.length > 3 ? "; …" : "") + ".");
                }
                if (missing.length) {
                    details.push(missing.length + " answer(s) have no active rule linked to an active recommendation. Examples: " +
                        missing.slice(0, 3).map(x => x.question + " — " + x.answer).join("; ") + (missing.length > 3 ? "; …" : "") + ".");
                }
                alert(details.join(" ") + " Complete the rules before saving scoring; each answer must allocate exactly 50 points.", "warning");
            } else {
                alert(
                    s.allocations.length
                        ? "Saved allocations loaded."
                        : "Suggested allocations — save to persist."
                );
            }

        } catch (e) {

            if (n === seq) {

                snapshot = null;

                alert(e.message, "danger");
            }
        }
    }

    // =====================================================
    // SAVE AND VERIFY SCORING DRAFT
    // =====================================================

    $("spSaveDraft").onclick = async () => {

        if (busy || !dirty || !valid() || !snapshot)
            return;

        busy = true;

        const controls = [
            ...root.querySelectorAll("button,input,select")
        ].filter(e => !e.disabled);

        controls.forEach(e => e.disabled = true);

        status();

        try {

            const allocations = qs.flatMap(q =>
                q.answers.flatMap(a =>
                    rs.map(r => ({
                        questionKey: q.id,
                        answerKey: a.id,
                        recommendationKey: r.id,
                        points: points(q.id, a.id, r.id)
                    }))
                )
            );

            const saved = await request(
                path(key, "scoring"),
                {
                    versionToken: snapshot.versionToken,
                    versionNumber: snapshot.versionNumber,
                    allocations
                }
            );

            snapshot = saved;

            const persisted = await request(
                path(key, "scoring")
            );

            const expected = new Map(
                allocations.map(a => [
                    cell(
                        a.questionKey,
                        a.answerKey,
                        a.recommendationKey
                    ),
                    a.points
                ])
            );

            if (
                persisted.versionToken !== saved.versionToken ||

                String(persisted.versionNumber) !==
                String(saved.versionNumber) ||

                !Array.isArray(persisted.allocations) ||

                persisted.allocations.length !== expected.size ||

                new Set(
                    persisted.allocations.map(a => cell(
                        a.questionKey,
                        a.answerKey,
                        a.recommendationKey
                    ))
                ).size !== expected.size ||

                persisted.allocations.some(a =>
                    expected.get(
                        cell(
                            a.questionKey,
                            a.answerKey,
                            a.recommendationKey
                        )
                    ) !== a.points
                )
            ) {
                throw Error(
                    "Save response received, but stored " +
                    "allocations could not be verified. " +
                    "Reload and check database."
                );
            }

            snapshot = persisted;

            dirty = false;

            const w = widgets.find(
                w => w.publicKey === key
            );

            if (w) {

                w.draftVersionNumber =
                    snapshot.versionNumber;

                w.hasDraft = true;

                window.AskPearlsWidgetVersion?.update(
                    "spWidgetVersion",
                    w
                );
            }

            alert(
                "Scoring draft saved successfully.",
                "success"
            );

            requestAnimationFrame(() => {

                if (!root.isConnected)
                    return;

                for (
                    let el = root;
                    el;
                    el = el.parentElement
                ) {

                    const overflow =
                        getComputedStyle(el).overflowY;

                    if (
                        /auto|scroll|overlay/.test(overflow) &&
                        el.scrollHeight > el.clientHeight
                    ) {
                        el.scrollTo({
                            top: 0,
                            behavior: "smooth"
                        });
                    }
                }

                window.scrollTo({
                    top: 0,
                    behavior: "smooth"
                });
            });

        } catch (e) {

            alert(e.message, "danger");

        } finally {

            busy = false;

            controls.forEach(e => e.disabled = false);

            status();
        }
    };

    // =====================================================
    // PAGE EVENTS
    // =====================================================

    $("spWidgetSelect").onchange = load;

    $("spEditQuestion").onchange = editAnswers;

    $("spEditAnswer").onchange = editor;

    $("spResetAllocations").onclick = () => {

        if (window.confirm(
            "Reset all draft allocations to suggested values?"
        )) {

            defaults();
            editor();
            results();
        }
    };

    $("spResetAnswers").onclick = () => {

        answers = new Map(
            qs.map(q => [ q.id, q.answers[ 0 ].id ])
        );

        visitor();
        results();
    };

    root.askPearlsCanLeave = () =>

        !busy && (
            !dirty ||
            window.confirm(
                "Discard unsaved scoring changes?"
            )
        );

    // =====================================================
    // INITIALIZE WIDGET SELECTOR
    // =====================================================

    request("/widgets")
        .then(d => {

            widgets = d.widgets ?? [];

            $("spWidgetSelect").innerHTML =
                opt("", "-- Select a widget --") +
                widgets.map(w =>
                    opt(w.publicKey, w.name)
                ).join("");

            $("spWidgetSelect").disabled = false;

        })
        .catch(e => alert(e.message, "danger"));

})();


