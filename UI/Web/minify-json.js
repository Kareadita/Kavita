const fs = require('fs');
const path = require('path');

const langsDir = 'dist/browser/assets/langs'; // Minified in place

// JSON.parse + JSON.stringify strips all whitespace natively. It is orders of magnitude faster than
// the jsonminify package (~50ms vs ~80s for all languages) and produces identical output.
// It also fails the build on invalid JSON, instead of silently shipping a broken language file.
for (const file of fs.readdirSync(langsDir)) {
    if (!file.endsWith('.json')) continue;

    const filePath = path.join(langsDir, file);
    try {
        const minified = JSON.stringify(JSON.parse(fs.readFileSync(filePath, 'utf8')));
        fs.writeFileSync(filePath, minified, 'utf8');
    } catch (err) {
        console.error(`Failed to minify ${file}: ${err.message}`);
        process.exit(1);
    }
    console.log(`Minified: ${file}`);
}
