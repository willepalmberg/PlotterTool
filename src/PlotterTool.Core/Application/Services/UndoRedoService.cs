using PlotterTool.Core.Domain.Shapes;
using System.Collections.Generic;

namespace PlotterTool.Core.Application.Services
{
    /// <summary>
    /// Undo/Redo-tjänst med kommandomönster.
    /// </summary>
    public class UndoRedoService
    {
        private readonly List<IUndoCommand> _undoStack = new();
        private readonly List<IUndoCommand> _redoStack = new();
        private readonly int _maxSteps;

        public event Action? StateChanged;

        public bool CanUndo => _undoStack.Count > 0;
        public bool CanRedo => _redoStack.Count > 0;
        public int UndoCount => _undoStack.Count;
        public int RedoCount => _redoStack.Count;

        public UndoRedoService(int maxSteps = 50)
        {
            _maxSteps = maxSteps;
        }

        public void Execute(IUndoCommand command)
        {
            command.Execute();
            _undoStack.Add(command);
            _redoStack.Clear();

            if (_undoStack.Count > _maxSteps)
                _undoStack.RemoveAt(0);

            StateChanged?.Invoke();
        }

        public void Undo()
        {
            if (!CanUndo) return;

            var command = _undoStack[_undoStack.Count - 1];
            _undoStack.RemoveAt(_undoStack.Count - 1);
            command.Undo();
            _redoStack.Add(command);

            StateChanged?.Invoke();
        }

        public void Redo()
        {
            if (!CanRedo) return;

            var command = _redoStack[_redoStack.Count - 1];
            _redoStack.RemoveAt(_redoStack.Count - 1);
            command.Execute();
            _undoStack.Add(command);

            StateChanged?.Invoke();
        }

        public void Clear()
        {
            _undoStack.Clear();
            _redoStack.Clear();
            StateChanged?.Invoke();
        }

        public void SetMaxSteps(int maxSteps)
        {
            // Not changing existing stack, just future limit
        }
    }

    /// <summary>
    /// Interface för undo-kommandon.
    /// </summary>
    public interface IUndoCommand
    {
        void Execute();
        void Undo();
        string Description { get; }
    }

    /// <summary>
    /// Basklass för property-ändringskommandon.
    /// </summary>
    public abstract class PropertyChangeCommand<T> : IUndoCommand
    {
        protected readonly T _target;
        protected readonly string _propertyName;
        protected readonly object _oldValue;
        protected readonly object _newValue;

        public string Description => $"Change {_propertyName}";

        protected PropertyChangeCommand(T target, string propertyName, object oldValue, object newValue)
        {
            _target = target;
            _propertyName = propertyName;
            _oldValue = oldValue;
            _newValue = newValue;
        }

        public virtual void Execute()
        {
            SetValue(_newValue);
        }

        public virtual void Undo()
        {
            SetValue(_oldValue);
        }

        protected abstract void SetValue(object value);
    }

    /// <summary>
    /// Kommando för att flytta en form.
    /// </summary>
    public class MoveShapeCommand : IUndoCommand
    {
        private readonly ShapeObject _shape;
        private readonly float _oldX, _oldY;
        private readonly float _newX, _newY;

        public string Description => $"Move shape {_shape.Id}";

        public MoveShapeCommand(ShapeObject shape, float newX, float newY)
        {
            _shape = shape;
            _oldX = shape.X;
            _oldY = shape.Y;
            _newX = newX;
            _newY = newY;
        }

        public void Execute()
        {
            _shape.X = _newX;
            _shape.Y = _newY;
        }

        public void Undo()
        {
            _shape.X = _oldX;
            _shape.Y = _oldY;
        }
    }

    /// <summary>
    /// Kommando för att ändra storlek på form.
    /// </summary>
    public class ResizeShapeCommand : IUndoCommand
    {
        private readonly ShapeObject _shape;
        private readonly float _oldW, _oldH;
        private readonly float _newW, _newH;

        public string Description => $"Resize shape {_shape.Id}";

        public ResizeShapeCommand(ShapeObject shape, float newW, float newH)
        {
            _shape = shape;
            _oldW = shape.Width;
            _oldH = shape.Height;
            _newW = newW;
            _newH = newH;
        }

        public void Execute()
        {
            _shape.Width = _newW;
            _shape.Height = _newH;
        }

        public void Undo()
        {
            _shape.Width = _oldW;
            _shape.Height = _oldH;
        }
    }

    /// <summary>
    /// Kommando för att rotera form.
    /// </summary>
    public class RotateShapeCommand : IUndoCommand
    {
        private readonly ShapeObject _shape;
        private readonly float _oldRotation, _newRotation;

        public string Description => $"Rotate shape {_shape.Id}";

        public RotateShapeCommand(ShapeObject shape, float newRotation)
        {
            _shape = shape;
            _oldRotation = shape.Rotation;
            _newRotation = newRotation;
        }

        public void Execute() => _shape.Rotation = _newRotation;
        public void Undo() => _shape.Rotation = _oldRotation;
    }

    /// <summary>
    /// Kommando för att lägga till/ta bort form.
    /// </summary>
    public class AddRemoveShapeCommand : IUndoCommand
    {
        private readonly List<ShapeObject> _collection;
        private readonly ShapeObject _shape;
        private readonly bool _isAdd;

        public string Description => _isAdd ? $"Add shape {_shape.Id}" : $"Remove shape {_shape.Id}";

        public AddRemoveShapeCommand(List<ShapeObject> collection, ShapeObject shape, bool isAdd)
        {
            _collection = collection;
            _shape = shape;
            _isAdd = isAdd;
        }

        public void Execute()
        {
            if (_isAdd)
                _collection.Add(_shape);
            else
                _collection.Remove(_shape);
        }

        public void Undo()
        {
            if (_isAdd)
                _collection.Remove(_shape);
            else
                _collection.Add(_shape);
        }
    }

    /// <summary>
    /// Kommando för boolesk operation.
    /// </summary>
    public class BooleanOperationCommand : IUndoCommand
    {
        private readonly List<ShapeObject> _collection;
        private readonly List<ShapeObject> _originalShapes;
        private readonly ShapeObject _result;
        private readonly int _insertIndex;

        public string Description => "Boolean operation";

        public BooleanOperationCommand(List<ShapeObject> collection, List<ShapeObject> operands, ShapeObject result, int insertIndex)
        {
            _collection = collection;
            _originalShapes = new List<ShapeObject>(operands);
            _result = result;
            _insertIndex = insertIndex;
        }

        public void Execute()
        {
            foreach (var s in _originalShapes)
                _collection.Remove(s);
            _collection.Insert(_insertIndex, _result);
        }

        public void Undo()
        {
            _collection.Remove(_result);
            foreach (var s in _originalShapes)
                _collection.Add(s);
        }
    }

    /// <summary>
    /// Kommando för alignment.
    /// </summary>
    public class AlignCommand : IUndoCommand
    {
        private readonly List<ShapeObject> _shapes;
        private readonly AlignType _type;
        private readonly List<(ShapeObject shape, float x, float y)> _oldStates;

        public string Description => $"Align {_type}";

        public AlignCommand(List<ShapeObject> shapes, AlignType type)
        {
            _shapes = shapes;
            _type = type;
            _oldStates = new List<(ShapeObject, float, float)>();
            foreach (var s in shapes)
                _oldStates.Add((s, s.X, s.Y));
        }

        public void Execute()
        {
            ShapeAlignment.Align(_shapes, _type);
        }

        public void Undo()
        {
            foreach (var (shape, x, y) in _oldStates)
            {
                shape.X = x;
                shape.Y = y;
            }
        }
    }

    /// <summary>
    /// Kommando för distribution.
    /// </summary>
    public class DistributeCommand : IUndoCommand
    {
        private readonly List<ShapeObject> _shapes;
        private readonly DistributeType _type;
        private readonly List<(ShapeObject shape, float x, float y)> _oldStates;

        public string Description => $"Distribute {_type}";

        public DistributeCommand(List<ShapeObject> shapes, DistributeType type)
        {
            _shapes = shapes;
            _type = type;
            _oldStates = new List<(ShapeObject, float, float)>();
            foreach (var s in shapes)
                _oldStates.Add((s, s.X, s.Y));
        }

        public void Execute()
        {
            ShapeAlignment.Distribute(_shapes, _type);
        }

        public void Undo()
        {
            foreach (var (shape, x, y) in _oldStates)
            {
                shape.X = x;
                shape.Y = y;
            }
        }
    }

    /// <summary>
    /// Kommando för ordning.
    /// </summary>
    public class OrderCommand : IUndoCommand
    {
        private readonly List<ShapeObject> _allShapes;
        private readonly List<ShapeObject> _selectedShapes;
        private readonly OrderType _type;
        private readonly List<int> _oldIndices;

        public string Description => $"Order {_type}";

        public OrderCommand(List<ShapeObject> allShapes, List<ShapeObject> selectedShapes, OrderType type)
        {
            _allShapes = allShapes;
            _selectedShapes = selectedShapes;
            _type = type;
            _oldIndices = new List<int>();
            foreach (var s in selectedShapes)
                _oldIndices.Add(_allShapes.IndexOf(s));
        }

        public void Execute()
        {
            foreach (var shape in _selectedShapes)
            {
                int index = _allShapes.IndexOf(shape);
                if (index >= 0)
                    ShapeAlignment.Order(_allShapes, _type, index);
            }
        }

        public void Undo()
        {
            // Restore original order
            var sorted = _selectedShapes.Zip(_oldIndices, (s, i) => (s, i))
                .OrderBy(t => t.i).Select(t => t.s).ToList();

            foreach (var s in sorted)
            {
                _allShapes.Remove(s);
                _allShapes.Insert(_oldIndices[_selectedShapes.IndexOf(s)], s);
            }
        }
    }

    /// <summary>
    /// Kommando för match size.
    /// </summary>
    public class MatchSizeCommand : IUndoCommand
    {
        private readonly List<ShapeObject> _shapes;
        private readonly MatchSizeType _type;
        private readonly List<(ShapeObject shape, float w, float h)> _oldStates;

        public string Description => $"Match size {_type}";

        public MatchSizeCommand(List<ShapeObject> shapes, MatchSizeType type)
        {
            _shapes = shapes;
            _type = type;
            _oldStates = new List<(ShapeObject, float, float)>();
            foreach (var s in shapes)
                _oldStates.Add((s, s.Width, s.Height));
        }

        public void Execute()
        {
            ShapeAlignment.MatchSize(_shapes, _type);
        }

        public void Undo()
        {
            foreach (var (shape, w, h) in _oldStates)
            {
                shape.Width = w;
                shape.Height = h;
            }
        }
    }
}