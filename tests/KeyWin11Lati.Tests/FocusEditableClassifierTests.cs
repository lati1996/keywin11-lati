using KeyWin11Lati.Core.Integration;
using Xunit;

namespace KeyWin11Lati.Tests;

public sealed class FocusEditableClassifierTests
{
    private static FocusElementSnapshot Snapshot(
        string controlType = "ControlType.Pane",
        string className = "",
        string automationId = "",
        string ariaRole = "",
        string processName = "notepad",
        bool isEnabled = true,
        bool isKeyboardFocusable = true,
        bool hasKeyboardFocus = true,
        bool hasValuePattern = false,
        bool isValueReadOnly = false,
        bool hasTextPattern = false,
        bool hasActiveCaret = false) =>
        new(
            controlType,
            className,
            automationId,
            ariaRole,
            processName,
            isEnabled,
            isKeyboardFocusable,
            hasKeyboardFocus,
            hasValuePattern,
            isValueReadOnly,
            hasTextPattern,
            hasActiveCaret);

    [Fact]
    public void StartMenuAndSearchHost_SearchTextBoxIsDetectedAsEditable()
    {
        var searchBox = Snapshot(
            controlType: "ControlType.Edit",
            automationId: "SearchTextBox",
            processName: "SearchHost",
            isKeyboardFocusable: false,
            hasKeyboardFocus: true);

        var startSearch = Snapshot(
            controlType: "ControlType.Custom",
            automationId: "QueryTextBox",
            processName: "StartMenuExperienceHost",
            isKeyboardFocusable: true,
            hasKeyboardFocus: true);

        Assert.True(FocusEditableClassifier.IsEditable(searchBox));
        Assert.True(FocusEditableClassifier.IsEditable(startSearch));
    }

    [Theory]
    [InlineData("textbox")]
    [InlineData("searchbox")]
    [InlineData("combobox")]
    public void BrowserAndWebView_AriaInputRolesAreDetectedAsEditable(string ariaRole)
    {
        var webInput = Snapshot(
            controlType: "ControlType.Custom",
            ariaRole: ariaRole,
            processName: "msedge");

        Assert.True(FocusEditableClassifier.IsEditable(webInput));
    }

    [Fact]
    public void DocumentWithActiveWin32Caret_IsEditable_ReadOnlyDocumentWithoutCaret_IsNot()
    {
        var editableDoc = Snapshot(
            controlType: "ControlType.Document",
            processName: "Code",
            hasActiveCaret: true);

        var readOnlyPage = Snapshot(
            controlType: "ControlType.Document",
            processName: "chrome",
            hasValuePattern: true,
            isValueReadOnly: true,
            hasActiveCaret: false);

        var staticWebPage = Snapshot(
            controlType: "ControlType.Document",
            processName: "chrome",
            hasValuePattern: false,
            hasActiveCaret: false);

        Assert.True(FocusEditableClassifier.IsEditable(editableDoc));
        Assert.False(FocusEditableClassifier.IsEditable(readOnlyPage));
        Assert.False(FocusEditableClassifier.IsEditable(staticWebPage));
    }

    [Fact]
    public void DisabledOrNonInteractiveButton_IsNotEditable()
    {
        var disabledEdit = Snapshot(controlType: "ControlType.Edit", isEnabled: false);
        var normalButton = Snapshot(controlType: "ControlType.Button");

        Assert.False(FocusEditableClassifier.IsEditable(disabledEdit));
        Assert.False(FocusEditableClassifier.IsEditable(normalButton));
    }

    [Fact]
    public void SameProcessAutocompletePopupOrGraceWindow_IgnoresNonEditableBlur()
    {
        var popupListItem = Snapshot(controlType: "ControlType.ListItem", processName: "chrome");
        var paneContainer = Snapshot(controlType: "ControlType.Pane", processName: "SearchHost");
        var button = Snapshot(controlType: "ControlType.Button", processName: "chrome");

        // Same process container / autocomplete popup is always ignored to prevent 1s disappear bug.
        Assert.True(FocusEditableClassifier.ShouldIgnoreNonEditableBlur(popupListItem, eventPid: 100, lastEditablePid: 100, msSinceLastAutoShow: 5000, postShowGraceMs: 2000));
        Assert.True(FocusEditableClassifier.ShouldIgnoreNonEditableBlur(paneContainer, eventPid: 100, lastEditablePid: 100, msSinceLastAutoShow: 5000, postShowGraceMs: 2000));

        // Same process button during 2s grace window is ignored, but allowed after grace window.
        Assert.True(FocusEditableClassifier.ShouldIgnoreNonEditableBlur(button, eventPid: 100, lastEditablePid: 100, msSinceLastAutoShow: 800, postShowGraceMs: 2000));
        Assert.False(FocusEditableClassifier.ShouldIgnoreNonEditableBlur(button, eventPid: 100, lastEditablePid: 100, msSinceLastAutoShow: 3000, postShowGraceMs: 2000));

        // Switching to a different non-editable process is allowed to auto-hide.
        Assert.False(FocusEditableClassifier.ShouldIgnoreNonEditableBlur(paneContainer, eventPid: 200, lastEditablePid: 100, msSinceLastAutoShow: 3000, postShowGraceMs: 2000));
    }
}
