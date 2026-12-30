# The release tests of WinForms-NT.PdfViewer, run by test-release.sh: the engine's (core/) and the control's, headless.
failed=
dotnet_test core core/tests/PdfViewer.Tests -c Release || failed=1
dotnet_test control tests/WinFormsNT.PdfViewer.Tests -c Release || failed=1
[ -z "$failed" ]
