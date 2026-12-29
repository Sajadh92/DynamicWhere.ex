/** @type {import('next').NextConfig} */
const nextConfig = {
  output: 'export',
  trailingSlash: true,
  images: { unoptimized: true },
  reactStrictMode: true,
  webpack: (config) => {
    // Gives every script a new name, once. Until 2026-12-29 a 404 met during a deploy was cached for
    // a year (public/_headers says why); a new name is what reaches a browser that still holds one.
    config.output.hashSalt = "2026-12-29";
    return config;
  },
};

export default nextConfig;
