(function () {
  var photo = "/assets/demo.svg";
  var responsive = "../assets/demo.svg 1x, ../assets/demo-2x.svg 2x";
  var img = document.getElementById("js-img");
  if (!img) return;
  img.src = photo;
  img.setAttribute("srcset", responsive);
})();
