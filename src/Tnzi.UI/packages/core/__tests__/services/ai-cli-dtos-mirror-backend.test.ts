// @vitest-environment node
import { describe, it, expect } from 'vitest';
import { readFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { CliRunActivityType, type CliRunActivity, type CliRunDto, type CliRuntimeDto } from '../../src/services/ai';

/**
 * The CLI run read models mirror `Tnzi.AI/Dtos/CliAgentDtos.cs`, which the server serializes in camelCase, and the
 * activity stream's kinds mirror `CliRunActivityTypes`. A property the TS side lacks is invisible to every UI built on
 * these types (a run waiting on a busy target looked like a silent spinner because `targetBusySince` was not typed), so
 * the C# sources are read and compared by name.
 */
const packageRoot = resolve(dirname(fileURLToPath(import.meta.url)), '../..');
const repoRoot = resolve(packageRoot, '../../../..');

function stripComments(text: string): string {
  return text.replace(/\/\*[\s\S]*?\*\//g, '').replace(/\/\/.*$/gm, '');
}

function backendProperties(className: string): string[] {
  const text = stripComments(readFileSync(join(repoRoot, 'src/Tnzi.AI/Dtos/CliAgentDtos.cs'), 'utf8'));
  const body = text.match(new RegExp(`\\bclass\\s+${className}\\b[^{]*\\{([\\s\\S]*?)\\n\\}`))?.[1];
  if (!body) throw new Error(`class ${className} not found`);
  return [...body.matchAll(/public\s+[\w<>?,\s[\]]+?\s+(\w+)\s*\{\s*get;/g)].map(
    (m) => m[1].charAt(0).toLowerCase() + m[1].slice(1),
  );
}

function frontendFields(interfaceName: string): string[] {
  const text = stripComments(readFileSync(join(packageRoot, 'src/services/ai/cli.ts'), 'utf8'));
  const body = text.match(new RegExp(`export interface ${interfaceName}\\s*\\{([\\s\\S]*?)\\n\\}`))?.[1];
  if (!body) throw new Error(`interface ${interfaceName} not found`);
  return [...body.matchAll(/^\s*(\w+)\??:/gm)].map((m) => m[1]);
}

function backendActivityTypes(): Record<string, string> {
  const text = stripComments(
    readFileSync(join(repoRoot, 'src/Tnzi.AI/Services/Interfaces/ICliRunActivityFeed.cs'), 'utf8'),
  );
  const body = text.match(/class\s+CliRunActivityTypes\s*\{([\s\S]*?)\n\}/)?.[1] ?? '';
  return Object.fromEntries([...body.matchAll(/const\s+string\s+(\w+)\s*=\s*"([^"]+)"/g)].map((m) => [m[1], m[2]]));
}

describe('CLI run DTOs mirror the backend', () => {
  it.each(['CliRunDto', 'CliRuntimeDto'])('%s carries every property of the C# DTO, and nothing else', (name) => {
    const backend = backendProperties(name);
    expect(backend.length).toBeGreaterThan(10);
    expect([...frontendFields(name)].sort()).toEqual([...backend].sort());
  });

  it('a run waiting on a busy target reads from a wire payload as typed', () => {
    const run = JSON.parse(
      '{"id":"r-1","status":"Pending","messageCount":0,"lastEventAt":null,' +
        '"targetBusySince":"2026-12-11T20:00:00Z","targetBusyReason":"Building the solution"}',
    ) as Pick<CliRunDto, 'id' | 'messageCount' | 'lastEventAt' | 'targetBusySince' | 'targetBusyReason'>;
    expect(run.targetBusySince).toBe('2026-12-11T20:00:00Z');
    expect(run.targetBusyReason).toBe('Building the solution');

    const runtime = JSON.parse(
      '{"busySince":"2026-12-11T20:00:00Z","busyReportedAt":"2026-12-11T20:05:00Z","busyReason":"Busy"}',
    ) as Pick<CliRuntimeDto, 'busySince' | 'busyReportedAt' | 'busyReason'>;
    expect(runtime.busyReportedAt).toBe('2026-12-11T20:05:00Z');
  });
});

describe('CliRunActivityType', () => {
  it('mirrors CliRunActivityTypes member for member', () => {
    const backend = backendActivityTypes();
    expect(backend.TargetBusy).toBe('run.target-busy');
    expect({ ...CliRunActivityType }).toEqual(backend);
  });

  it('a target-busy frame parses as a CliRunActivity', () => {
    const frame = JSON.parse(
      '{"type":"run.target-busy","epoch":"e-1","sequence":4,"runId":"r-1","threadId":"t-1","at":"2026-12-11T20:00:00Z"}',
    ) as CliRunActivity;
    expect(frame.type).toBe(CliRunActivityType.TargetBusy);
  });
});
