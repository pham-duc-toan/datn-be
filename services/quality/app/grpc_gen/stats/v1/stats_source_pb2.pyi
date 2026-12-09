from google.protobuf.internal import containers as _containers
from google.protobuf import descriptor as _descriptor
from google.protobuf import message as _message
from collections.abc import Iterable as _Iterable, Mapping as _Mapping
from typing import ClassVar as _ClassVar, Optional as _Optional, Union as _Union

DESCRIPTOR: _descriptor.FileDescriptor

class DailyStatsRequest(_message.Message):
    __slots__ = ("from_date", "to_date")
    FROM_DATE_FIELD_NUMBER: _ClassVar[int]
    TO_DATE_FIELD_NUMBER: _ClassVar[int]
    from_date: str
    to_date: str
    def __init__(self, from_date: _Optional[str] = ..., to_date: _Optional[str] = ...) -> None: ...

class DailyMetric(_message.Message):
    __slots__ = ("metric", "date", "value")
    METRIC_FIELD_NUMBER: _ClassVar[int]
    DATE_FIELD_NUMBER: _ClassVar[int]
    VALUE_FIELD_NUMBER: _ClassVar[int]
    metric: str
    date: str
    value: int
    def __init__(self, metric: _Optional[str] = ..., date: _Optional[str] = ..., value: _Optional[int] = ...) -> None: ...

class DailyStatsResponse(_message.Message):
    __slots__ = ("metrics",)
    METRICS_FIELD_NUMBER: _ClassVar[int]
    metrics: _containers.RepeatedCompositeFieldContainer[DailyMetric]
    def __init__(self, metrics: _Optional[_Iterable[_Union[DailyMetric, _Mapping]]] = ...) -> None: ...

class CoverageRequest(_message.Message):
    __slots__ = ()
    def __init__(self) -> None: ...

class CoverageResponse(_message.Message):
    __slots__ = ("first_date", "ready_through")
    FIRST_DATE_FIELD_NUMBER: _ClassVar[int]
    READY_THROUGH_FIELD_NUMBER: _ClassVar[int]
    first_date: str
    ready_through: str
    def __init__(self, first_date: _Optional[str] = ..., ready_through: _Optional[str] = ...) -> None: ...
