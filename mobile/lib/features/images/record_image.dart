import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:image_picker/image_picker.dart';

import '../../core/l10n/app_language.dart';
import '../../shared/theme/build_pro_tokens.dart';
import '../authentication/data/authenticated_transport.dart';

class ImageRequestScope extends InheritedWidget {
  const ImageRequestScope({
    super.key,
    required this.request,
    required super.child,
  });

  final AuthenticatedRequest? request;

  static AuthenticatedRequest? of(BuildContext context) =>
      context.dependOnInheritedWidgetOfExactType<ImageRequestScope>()?.request;

  @override
  bool updateShouldNotify(ImageRequestScope oldWidget) =>
      request != oldWidget.request;
}

class RecordImage extends StatelessWidget {
  static final _identifier = RegExp(
    r'^[\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12}$',
    caseSensitive: false,
  );

  const RecordImage({
    super.key,
    required this.kind,
    required this.id,
    required this.label,
    this.supplierId,
    this.fallback = const SizedBox.shrink(),
    this.edit = false,
    this.onChanged,
    this.height = 156,
    this.width,
  });

  final String kind;
  final String? id;
  final String label;
  final String? supplierId;
  final Widget fallback;
  final bool edit;
  final VoidCallback? onChanged;
  final double height;
  final double? width;

  @override
  Widget build(BuildContext context) {
    final request = ImageRequestScope.of(context);
    final supplier = supplierId;
    if (request == null ||
        !_identifier.hasMatch(id ?? '') ||
        supplier != null && !_identifier.hasMatch(supplier)) {
      return fallback;
    }
    final path = supplier == null
        ? '/images/$kind/$id'
        : '/images/supplier-products/$supplier/materials/$id';
    return _ImageResource(
      key: ValueKey(path),
      request: request,
      path: path,
      image: this,
    );
  }
}

class _ImageResource extends StatefulWidget {
  const _ImageResource({
    super.key,
    required this.path,
    required this.request,
    required this.image,
  });
  final String path;
  final AuthenticatedRequest request;
  final RecordImage image;

  @override
  State<_ImageResource> createState() => _ImageResourceState();
}

class _ImageResourceState extends State<_ImageResource> {
  static const _maxBytes = 5 * 1024 * 1024;
  final _cancel = RequestCancellation();
  MemoryImage? _saved;
  MemoryImage? _draft;
  String? _contentType;
  String? _revision;
  String? _notice;
  bool _hasImage = false;
  bool _canWrite = false;
  bool _busy = false;

  @override
  void initState() {
    super.initState();
    _load();
  }

  @override
  void dispose() {
    _cancel.cancel();
    _saved?.evict();
    _draft?.evict();
    super.dispose();
  }

  Future<void> _load([Object? status, bool reconcile = true]) async {
    try {
      final value =
          status ??
          (await widget.request(
            '${widget.path}/status',
            cancellation: _cancel,
          )).data;
      if (!mounted || value is! Map || value['revision'] is! String) return;
      final revision = value['revision'] as String;
      final hasImage = value['hasImage'] == true;
      setState(() {
        if (revision != _revision || !hasImage) {
          _saved?.evict();
          _saved = null;
        }
        _revision = revision;
        _hasImage = hasImage;
        _canWrite = value['canWrite'] == true;
      });
      if (!hasImage || _saved != null) return;
      try {
        final file = await widget.request(widget.path, cancellation: _cancel);
        if (!mounted || _revision != revision) return;
        if (file.data is Uint8List && file.etag == revision) {
          setState(() => _saved = MemoryImage(file.data as Uint8List));
        } else if (reconcile) {
          await _load(null, false);
        }
      } on ResourceFailure catch (error) {
        if (mounted && reconcile && [403, 404].contains(error.status)) {
          await _load(null, false);
        }
      }
    } on ResourceFailure catch (error) {
      if (mounted && (error.status == 403 || error.status == 404)) {
        setState(() {
          _saved?.evict();
          _saved = null;
          _canWrite = false;
        });
      }
    } on RequestCancelled {
      // The workspace or record was closed.
    }
  }

  Future<void> _choose() async {
    setState(() {
      _busy = true;
      _notice = null;
    });
    try {
      final file = await ImagePicker().pickImage(
        source: ImageSource.gallery,
        requestFullMetadata: false,
      );
      if (file == null || !mounted) return;
      final length = await file.length();
      final bytes = length > 0 && length <= _maxBytes
          ? await file.readAsBytes()
          : null;
      if (!mounted) return;
      final type = bytes != null && bytes.length <= _maxBytes
          ? _format(bytes)
          : null;
      setState(() {
        _draft?.evict();
        _draft = type == null ? null : MemoryImage(bytes!);
        _contentType = type;
        if (type == null) _notice = 'Choose a JPEG or PNG image up to 5 MB.';
      });
    } on Exception {
      if (mounted) {
        setState(() => _notice = 'The image could not be saved. Try again.');
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  static String? _format(Uint8List bytes) {
    if (bytes.length >= 3 &&
        bytes[0] == 255 &&
        bytes[1] == 216 &&
        bytes[2] == 255) {
      return 'image/jpeg';
    }
    const png = [137, 80, 78, 71, 13, 10, 26, 10];
    if (bytes.length >= png.length &&
        List.generate(
          png.length,
          (i) => bytes[i] == png[i],
        ).every((match) => match)) {
      return 'image/png';
    }
    return null;
  }

  void _cancelPreview() {
    _draft?.evict();
    setState(() => _draft = null);
  }

  Future<void> _change({required bool remove}) async {
    final revision = _revision;
    if (_busy || !_canWrite || revision == null || !remove && _draft == null) {
      return;
    }
    setState(() {
      _busy = true;
      _notice = null;
    });
    try {
      final response = await widget.request(
        widget.path,
        method: remove ? 'DELETE' : 'PUT',
        body: remove
            ? null
            : {'imageBytes': _draft!.bytes, 'imageType': _contentType},
        ifMatch: revision,
        cancellation: _cancel,
      );
      if (!mounted) return;
      _cancelPreview();
      await _load(response.data);
      if (mounted) widget.image.onChanged?.call();
    } on ResourceFailure catch (error) {
      if (!mounted) return;
      setState(
        () => _notice = switch (error.status) {
          412 => 'The image changed. Review it before trying again.',
          400 || 413 || 415 || 422 =>
            'Choose a JPEG or PNG image up to 5 MB and 4096 × 4096 pixels.',
          _ => 'The image could not be saved. Try again.',
        },
      );
      if ([403, 404, 412, 428].contains(error.status)) await _load();
    } on RequestCancelled {
      // The workspace or record was closed.
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final props = widget.image;
    Widget photo(MemoryImage image, String label) => ClipRRect(
      borderRadius: BorderRadius.circular(BpRadius.sm),
      child: Image(
        image: image,
        fit: BoxFit.cover,
        width: props.width,
        height: props.height,
        semanticLabel: context.tr(label),
        errorBuilder: (_, _, _) => props.fallback,
      ),
    );
    final saved = _saved;
    final current = saved == null ? props.fallback : photo(saved, props.label);
    if (!props.edit || !_canWrite) return current;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        current,
        if (_draft case final draft?) photo(draft, 'Image preview'),
        Wrap(
          spacing: BpSpace.sm,
          children: [
            TextButton(
              onPressed: _busy ? null : _choose,
              child: Text(
                context.tr(_hasImage ? 'Choose replacement' : 'Choose image'),
              ),
            ),
            if (_draft != null) ...[
              TextButton(
                onPressed: _busy ? null : () => _change(remove: false),
                child: Text(context.tr('Save image')),
              ),
              TextButton(
                onPressed: _busy ? null : _cancelPreview,
                child: Text(context.tr('Cancel preview')),
              ),
            ],
            if (_hasImage)
              TextButton(
                onPressed: _busy ? null : () => _change(remove: true),
                child: Text(context.tr('Remove image')),
              ),
          ],
        ),
        if (_notice case final notice?)
          Semantics(liveRegion: true, child: Text(context.tr(notice))),
      ],
    );
  }
}
