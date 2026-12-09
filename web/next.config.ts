import type { NextConfig } from "next";
import { PHASE_DEVELOPMENT_SERVER } from "next/constants";

// Production: a static export served by ASP.NET from wwwroot (same origin as /api).
// Development: `next dev` proxies /api to the local ASP.NET API, so cookies stay first-party.
// Rewrites are not allowed together with `output: 'export'`, hence the split by phase.
const API_DEV_URL = process.env.API_DEV_URL ?? "https://localhost:7555";

export default function config(phase: string): NextConfig {
  const base: NextConfig = {
    // Not supported with static exports (see node_modules/next/dist/docs/app/guides/static-exports.md).
    cacheComponents: false,
    partialPrefetching: false,
    turbopack: {
      rules: {
        "*.css": {
          loaders: ["@tailwindcss/turbopack"],
          as: "*.css",
        },
      },
    },
  };

  if (phase === PHASE_DEVELOPMENT_SERVER) {
    return {
      ...base,
      async rewrites() {
        return [{ source: "/api/:path*", destination: `${API_DEV_URL}/api/:path*` }];
      },
    };
  }

  return { ...base, output: "export", images: { unoptimized: true } };
}
