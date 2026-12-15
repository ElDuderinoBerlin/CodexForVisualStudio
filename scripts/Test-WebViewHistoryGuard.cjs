const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const nodes = new Map();
function getElementById(id) {
    if (!nodes.has(id)) nodes.set(id, { dataset: {} });
    return nodes.get(id);
}

let messageListener;
const context = {
    document: { documentElement: { lang: 'en' }, getElementById, readyState: 'complete' },
    window: {
        addEventListener(name, listener) {
            if (name === 'message') messageListener = listener;
        }
    }
};
const source = path.join(__dirname, '../CodexVsix/UI/CodexWebview/codex-visual-studio-history-guard.js');
vm.runInNewContext(fs.readFileSync(source, 'utf8'), context);

function navigate(threadId) {
    messageListener({ data: { type: 'history-window-state', threadId, isVisible: true } });
}

function updateCompaction(threadId, state) {
    messageListener({ data: { type: 'history-compaction-state', threadId, ...state } });
}

const button = getElementById('codex-vs-history-compact');
const result = getElementById('codex-vs-history-result');
navigate('first');
updateCompaction('first', { isCompacting: true });
assert.equal(button.disabled, true);
navigate('second');
assert.equal(button.disabled, false);
updateCompaction('first', { isCompacting: false, succeeded: true });
assert.equal(result.textContent, '');
navigate('first');
assert.equal(button.disabled, false);
assert.notEqual(result.textContent, '');
