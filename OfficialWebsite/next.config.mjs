/** @type {import('next').NextConfig} */
const nextConfig = {
  output: 'export',
  trailingSlash: true,
  images: { unoptimized: true },
  reactStrictMode: true,
  experimental: {
    // The stylesheet goes inside each page (about 7 KB compressed). For a minute after a deploy
    // Cloudflare answers from the old version and the new one, and an open tab can outlive its build:
    // as a file of its own the stylesheet can then be a 404, and the page shows with no styling.
    inlineCss: true,
  },
  webpack: (config) => {
    // Gives every script a new name. Until 2026-12-29 a 404 met during a deploy was cached for a year
    // (public/_headers says why), and the deploy that ended that rule was itself still answered under
    // it for a minute. So the names change once more, now that the rule is gone from the live site.
    config.output.hashSalt = "2026-12-29-2";
    return config;
  },
};

export default nextConfig;
