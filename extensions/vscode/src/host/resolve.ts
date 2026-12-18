import { existsSync, statSync } from "node:fs";
import { homedir } from "node:os";
import { posix, win32 } from "node:path";

/**
 * A terminal started with `shellPath` needs an absolute path to a real file; a bare command name such as
 * "aspire-workspace" is not looked up on PATH ("Path to shell executable does not exist"). This resolves a
 * command to an absolute path the way a shell would, plus the default dotnet tool folder, which is often
 * missing from the PATH of a GUI-started VS Code.
 */
export function resolveExecutable(
  command: string,
  environment: NodeJS.ProcessEnv = process.env,
  platform: NodeJS.Platform = process.platform,
  home: string = homedir(),
  exists: (path: string) => boolean = isFile,
): string | undefined {
  // Path rules follow the platform being resolved for, not the one the code runs on (keeps the tests host independent).
  const { delimiter, isAbsolute, join } = platform === "win32" ? win32 : posix;
  const extensions = platform === "win32" ? ["", ...(environment["PATHEXT"] ?? ".EXE;.CMD;.BAT").split(";").filter(Boolean)] : [""];

  const candidates = (base: string): string[] => extensions.map((ext) => base + ext);

  if (isAbsolute(command) || command.includes("/") || command.includes("\\")) {
    return candidates(command).find(exists);
  }

  const folders = (environment["PATH"] ?? environment["Path"] ?? "").split(delimiter).filter(Boolean);
  folders.push(join(home, ".dotnet", "tools"));
  for (const folder of folders) {
    const hit = candidates(join(folder, command)).find(exists);
    if (hit) {
      return hit;
    }
  }
  return undefined;
}

function isFile(path: string): boolean {
  try {
    return existsSync(path) && statSync(path).isFile();
  } catch {
    return false;
  }
}
