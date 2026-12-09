let editor = null;

export function initializeEditor(element) {

    if (!element || !element.isConnected) {
        return false;
    }

    // Prevent duplicate initialization
    let existingEditor = Quill.find(element);

    if (existingEditor) {
        editor = existingEditor;
        return true;
    }

    editor = new Quill(element, {
        theme: 'snow',
        placeholder: 'Enter your investigation and resolution details...',
        modules: {
            toolbar: [
                ['bold', 'italic', 'underline'],
                [{ list: 'ordered' }, { list: 'bullet' }],
                [{ align: [] }]
                
            ]
        }
    });

    return true;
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