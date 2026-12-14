using Socordia.CodeAnalysis.AST;

namespace Socordia.LSP.Analysis;

// Offers an edit that is not tied to a diagnostic, such as sorting the imports. Shown as a refactoring action.
public interface IRefactoringProvider
{
    // The title shown in the editor's action menu.
    string Title { get; }

    // Returns the edits for the document, or nothing when the refactoring does not apply.
    CodeFix? Refactor(CompilationUnit unit, string documentText);
}