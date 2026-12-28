const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const source = fs.readFileSync(path.join(__dirname, '../AskPearlsCS_PORTAL/wwwroot/app_js/app_user_initials_js.js'), 'utf8');
class Element {
    constructor(tagName) { this.tagName = tagName; this.children = []; this.events = {}; }
    replaceChildren(...children) { this.children = children; }
    appendChild(child) { this.children.push(child); }
    set textContent(value) { this.children = [{ nodeValue: value }]; }
    get textContent() { return this.children.map(c => c.nodeValue || '').join(''); }
    addEventListener(event, fn) { this.events[event] = fn; }
    fire(event) { this.events[event]?.(); }
}
const window = {};
const nodes = [new Element('span'), new Element('div')];
let completeFetch;
const document = {
    readyState: 'complete',
    querySelector: () => nodes[0],
    querySelectorAll: () => nodes,
    createTextNode: nodeValue => ({ nodeValue }),
    createElement: tag => new Element(tag)
};
const fetch = () => new Promise(resolve => { completeFetch = resolve; });
vm.runInNewContext(source, { window, document, fetch, Intl, URL });
const { setProfile, renderAvatar } = window.AskPearlsUserAvatar;
const first = 'https://lh3.googleusercontent.com/a/Example=s96-c';
const second = 'https://lh3.googleusercontent.com/a/Another=s96-c';
const name = { firstName: 'Shaymaa', lastName: 'Hafez' };
function check(label, fn) { fn(); console.log('PASS: ' + label); }
(async () => {
    check('Both header locations render initials until photo loads', () => {
        setProfile({ ...name, googleAvatarImageUrl: first });
        for (const node of nodes) {
            assert.equal(node.textContent, 'SH');
            const img = node.children[1];
            assert.equal(img.src, first);
            assert.equal(img.hidden, true);
            assert.equal(img.referrerPolicy, 'no-referrer');
            img.fire('load');
            assert.equal(node.children[0], img);
            assert.equal(img.hidden, false);
        }
    });
    check('Name update preserves loaded photo', () => {
        const img = nodes[0].children[0];
        setProfile({ firstName: 'Alice', lastName: 'Brown', googleAvatarImageUrl: first });
        assert.equal(nodes[0].children[0], img);
        img.fire('error');
        assert.equal(nodes[0].textContent, 'AB');
    });
    check('Broken photo falls back to initials', () => {
        const node = new Element('div');
        renderAvatar(node, first, 'SH');
        node.children[1].fire('error');
        assert.equal(node.textContent, 'SH');
        assert.equal(node.children.length, 1);
    });
    check('Changed image ignores a stale load event', () => {
        const node = new Element('div');
        renderAvatar(node, first, 'SH');
        const old = node.children[1];
        renderAvatar(node, second, 'SH');
        const latest = node.children[1];
        old.fire('load');
        assert.equal(node.children[1], latest);
        latest.fire('load');
        assert.equal(node.children[0], latest);
    });
    check('Missing photo replaces a pending image', () => {
        const node = new Element('div');
        renderAvatar(node, first, 'SH');
        const old = node.children[1];
        renderAvatar(node, null, 'SH');
        old.fire('load');
        assert.equal(node.textContent, 'SH');
        assert.equal(node.children.length, 1);
    });
    check('Reject invalid or untrusted picture URLs', () => {
        for (const value of ['http://lh3.googleusercontent.com/a', 'https://googleusercontent.com.evil.test/x',
             'https://evilgoogleusercontent.com/a', 'https://user@lh3.googleusercontent.com/a',
             'https://lh3.googleusercontent.com:444/a', 'https://lh3.googleusercontent.com/a#fragment',
             'javascript:alert(1)', 'data:image/png;base64,abc', 'https://lh3.googleusercontent.com/a b',
             'https://lh3.googleusercontent.com/' + 'a'.repeat(2100)]) {
            const node = new Element('div');
            renderAvatar(node, value, 'SH');
            assert.equal(node.textContent, 'SH', value);
            assert.equal(node.children.length, 1, value);
        }
    });
    check('Arabic and email initials still work', () => {
        setProfile({ firstName: 'شيماء', lastName: 'حافظ' });
        assert.equal(nodes[0].textContent, 'شح');
        setProfile({ email: 'hello@example.com' });
        assert.equal(nodes[0].textContent, 'HE');
    });
    completeFetch({ ok: true, json: async () => ({success: true, settings: {firstName:'Old',lastName:'Profile'}}) });
    await new Promise(resolve => setImmediate(resolve));
    check('Stale header settings response cannot override newer profile', () => assert.equal(nodes[0].textContent, 'HE'));
    console.log('All Google avatar rendering checks passed.');
})().catch(e => { console.error(e); process.exitCode = 1; });
