// Extra webpack configuration required by cornerstone3D / NgCornerstone.
// The Angular CLI builder is swapped to @angular-builders/custom-webpack in angular.json.
module.exports = {
  resolve: {
    fallback: {
      // Cornerstone codecs and dicom-image-loader reference Node built-ins that do not exist in the browser.
      fs: false,
      crypto: false,
      path: require.resolve('path-browserify')
    }
  },
  module: {
    parser: {
      javascript: {
        url: true,
        worker: ['*']
      }
    },
    rules: [
      // Codec packages load their WebAssembly modules through `new URL(..., import.meta.url)`.
      {
        test: /\.wasm$/,
        type: 'asset/resource'
      }
    ]
  }
};
