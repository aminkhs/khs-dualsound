import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";

export default defineConfig({
  plugins: [react()],
  base: "./",
  build: {
    outDir: "../src/KhsDualSound.App/wwwroot",
    emptyOutDir: true
  }
});
