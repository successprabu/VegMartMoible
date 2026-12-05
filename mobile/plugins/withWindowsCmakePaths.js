const { withAppBuildGradle } = require('expo/config-plugins');

module.exports = function withWindowsCmakePaths(config) {
  if (process.platform !== 'win32') return config;

  return withAppBuildGradle(config, config => {
    const gradle = config.modResults;
    const defaultConfig = '    defaultConfig {';
    const option = '-DCMAKE_OBJECT_PATH_MAX=235';
    if (gradle.contents.includes(option)) return config;
    if (gradle.language !== 'groovy' || !gradle.contents.includes(defaultConfig)) {
      throw new Error('The Android Gradle template changed. Review the Windows CMake path setting.');
    }

    gradle.contents = gradle.contents.replace(defaultConfig, [
      defaultConfig,
      '        externalNativeBuild {',
      '            cmake {',
      `                arguments "${option}"`,
      '            }',
      '        }',
    ].join('\n'));
    return config;
  });
};
