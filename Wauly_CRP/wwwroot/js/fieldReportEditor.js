let editor = null;

export function initializeEditor(element) {

    if (editor) {
        editor = null;
    }

    editor = new Quill(element, {
        theme: 'snow',
        placeholder: 'Enter your investigation and resolution details...',
        modules: {
            toolbar: [
                ['bold', 'italic', 'underline'],
                [{ list: 'ordered' }, { list: 'bullet' }],
                [{ align: [] }],
                ['clean']
            ]
        }
    });
}

export function getEditorContent() {

    if (!editor) {
        return '';
    }

    return editor.root.innerHTML;
}

export function clearEditor() {

    if (editor) {
        editor.setText('');
    }
}