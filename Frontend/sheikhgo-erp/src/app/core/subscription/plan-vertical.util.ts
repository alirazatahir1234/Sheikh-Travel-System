import { PlanVertical } from './subscription.models';

/**
 * The modules a new plan starts with. A vertical that is composed of others (Enterprise) takes the union
 * of the ones that were picked; an add-on that is already included is not offered again.
 */
export function startingModules(
  vertical: PlanVertical, picked: readonly string[], all: readonly PlanVertical[]
): { modules: string[]; addOns: string[] } {
  const parts = vertical.includedVerticals.length ? all.filter(v => picked.includes(v.code)) : [vertical];
  const modules = [...new Set(parts.flatMap(v => v.includedModuleCodes))];
  const addOns = [...new Set([...parts, vertical].flatMap(v => v.addOnModuleCodes))].filter(m => !modules.includes(m));
  return { modules, addOns };
}
