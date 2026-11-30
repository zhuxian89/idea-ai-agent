import assert from "node:assert/strict";
import { createRequire } from "node:module";
import { fileURLToPath } from "node:url";
import { test } from "node:test";

const require = createRequire(import.meta.url);
const { build } = createRequire(require.resolve("vite"))("esbuild");
test("card activity labels, native reactions, parallel scopes and clear", async () => {
  const bundle = await build({
    stdin: { resolveDir: fileURLToPath(new URL("../src", import.meta.url)), contents:
      'export * from "./components/collab/collabActivityDisplay"; export * from "./services/activityReaction";' },
    platform: "node", bundle: true, format: "cjs", write: false,
  });
  const output = { exports: {} };
  new Function("module", "exports", "require", bundle.outputFiles[0].text)(output, output.exports, require);
  const { CollabActivities, activityVerb, activityLabel, toolReaction } = output.exports;
  const store = new CollabActivities();
  let changes = 0;
  const unsubscribe = store.subscribe(() => changes++);
  const read = { run_id: "r", key: "a", scope: "turn", op: "read", object: "main.go", state: "running" };
  assert.equal(activityVerb(read.op), "读取");
  assert.equal(activityLabel(read), "读取 main.go");
  assert.equal(toolReaction(read.op).emoji, "👨‍💻");
  assert.equal(activityLabel({ ...read, object: "", op: "execute", state: "recent" }), "最近：运行");
  store.update(read);
  store.update({ ...read });
  store.update({ ...read, key: "b" });
  store.update({ ...read, scope: "step" });
  store.update({ ...read, state: "clear" });
  assert.equal(changes, 4);
  assert.equal(store.get("r", "turn", "a"), undefined);
  assert.equal(store.get("r", "turn", "b").object, "main.go");
  assert.equal(store.get("r", "step", "a").object, "main.go");
  store.reset();
  assert.equal(store.get("r", "turn", "b"), undefined);
  unsubscribe();
});
