// Tooba lease guard for OpenCode workers dispatched by Paperclip.
// Active only when PAPERCLIP_AGENT_ID is set (Paperclip run); otherwise a no-op.
// Blocks file writes outside the worker's active lease and Git index mutations
// without the res:git-index lease. Registry: scripts/orchestration/tooba-orch.mjs.
import { appendEvent, guardDecision } from "../../scripts/orchestration/tooba-orch.mjs";

const WRITE_TOOLS = new Set(["write", "edit", "multiedit", "patch", "apply_patch", "notebook_edit", "bash", "shell"]);
const announced = (globalThis.__toobaLeaseGuardAnnounced ??= new Set());

function enforce(tool, args) {
  const agentId = process.env.PAPERCLIP_AGENT_ID;
  if (!agentId || !WRITE_TOOLS.has(tool)) return;
  if (!announced.has(agentId)) {
    announced.add(agentId);
    appendEvent({ type: "guard.loaded", runtime: "opencode", agentId, runId: process.env.PAPERCLIP_RUN_ID ?? null });
  }
  const d = guardDecision({ agentId, taskId: process.env.PAPERCLIP_TASK_ID, tool, input: args });
  if (d.allowed) return;
  appendEvent({ type: "guard.deny", runtime: "opencode", agentId, tool, reason: d.reason, target: d.target ?? null, runId: process.env.PAPERCLIP_RUN_ID ?? null });
  throw new Error(`Tooba lease guard: ${d.reason} ${d.target ?? ""}. Write only inside your leased paths; Git index changes belong to the integration lane.`);
}

export default {
  id: "tooba-lease-guard",

  async setup(ctx) {
    await ctx.tool.hook("execute.before", (event) => enforce(event.tool, event.input));
  },

  async server() {
    return {
      "tool.execute.before": async (input, output) => enforce(input.tool, output.args),
    };
  },
};
